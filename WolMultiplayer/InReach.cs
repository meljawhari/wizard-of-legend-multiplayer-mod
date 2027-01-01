using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Diagnostics;
using WolMultiplayer.Network;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

namespace WolMultiplayer
{
    // Four arcana take whoever is in reach, and do something else if there is nobody:
    //   Tele Strike        looks before each of its strikes (9 units). With nobody there it does not strike, and is over;
    //   Ice Wave           its signature sends a wave at each of up to six (12 units), and with nobody there three in a ring;
    //   Vine Pull Dash     a vine for each of up to eight (4.25 units); up to the fifth the others grasp at nothing;
    //   Grasping Earth     a rock runs to each one in the ring of its cast, and to nobody else.
    // Every screen looked for itself. By the shared dice they took the same ones of those in reach (AttackDice.OneTarget), but whether somebody stood in it was each
    // screen's own answer: an enemy that is thrown about is up to a unit elsewhere, one can stand behind the edge of a wall, and the last one is dead on the host a
    // round trip before a guest hears of it. Electric Aura had the same fault (ShotPlaceSync.AuraStrikes).
    // Now the host tells whom each look found, or that it found nobody (ReachWords). A guest's cast, the own wizard's too, begins at once with whom it finds here, or with
    // the host's if the word is here already. When a word comes that is another one, what is there is set right: a strike goes to whom the host's struck or goes out, a wave
    // hunts another one, comes up late or goes out, a vine takes hold of somebody or lets go, a rock comes up late or goes out. A Tele Strike that finds nobody here, but somebody close to the edge, waits
    // for the word, or its wizard would be back too early. The damage is the host's in any case.
    // The signature of Tele Strike strikes in five rows at once. Their looks were counted through the whole cast, but which of two rows is first is a matter of a frame: the word about one
    // row's strike then moved another row's, and each struck from another side (spells-lightning 2026-12-29_22-27-16, 221.3 s: 8.1 units apart). So each row counts for itself (StrikeRows).
    // A look of one row that finds nobody ends the cast only if there is no other row, as in the game.
    [ModFeature]
    internal static class InReach
    {
        private const string Looks = "GetTargetPosition"; // of Tele Strike
        private const float StrikeReach = 9f;

        private sealed class Made
        {
            public int Look, Key;
            public object? Row;       // of a strike: its place in the game's list
            public Component? It;     // a wave or a vine
            public GameObject? Body;  // of a strike
            public Vector2 At;        // whom it struck stood there
            public float Since;
        }

        private sealed class Cast
        {
            public Player.SkillState Arcana = null!;
            public byte Kind, Slot;
            public ushort Number; // AttackDice.CastNumber
            public CastId Id;
            public int LastLook;                                 // its number
            public readonly List<int> Looks = new List<int>();   // how often each row of strikes has looked. The others have one row
            public int RowCount = 1;
            public List<int> Keys = new List<int>();             // whom the last look took
            public List<GameObject> InReach = new List<GameObject>(); // guest: all that it found
            public Vector2 From, Way;
            public Random.State Dice;                            // as they stood after the look
            public int Seed, Before;                             // of the attack, and how many things it had made
            public readonly List<Made> Things = new List<Made>();
            public bool Struck;                                  // the last look found somebody, and the strike comes now
            public bool IsOver;                                  // guest: the host's found nobody
            public int WaitsFor = -1;                            // guest: this look
            public float WaitsUntil;
            public object[] Rows = new object[0];                // of the strikes: the state forgets them as it ends, and late ones go on with them
        }

        private static readonly Cast?[,] _casts = new Cast?[NetManager.MaxSlots, 4];
        private static readonly ReachWords _words = new ReachWords();
        private static Cast? _vines; // makes a vine right now

        private static readonly AccessTools.FieldRef<Player.SummonIceWaveState, IceWaveBase> NewWave = AccessTools.FieldRefAccess<Player.SummonIceWaveState, IceWaveBase>("currentIW");
        private static readonly AccessTools.FieldRef<Wave, Transform?> Hunts = AccessTools.FieldRefAccess<Wave, Transform?>("targetTrans");
        private static readonly AccessTools.FieldRef<Player.SkillState, Vector2> Aim = AccessTools.FieldRefAccess<Player.SkillState, Vector2>("inputVector");
        private static readonly AccessTools.FieldRef<Player.UseGraspingEarth, GraspingEarthWave> NewRock = AccessTools.FieldRefAccess<Player.UseGraspingEarth, GraspingEarthWave>("currentWave");
        private static readonly MethodInfo MakeRock = Method(typeof(Player.UseGraspingEarth), "CreateGraspingWave");
        private static readonly MethodInfo MakeWave = Method(typeof(Player.SummonIceWaveState), "CreateIceWave"), SetWave = Method(typeof(Player.SummonIceWaveState), "SetUltVars"),
            MakeVine = Method(typeof(Player.VinePullDash), "CreateVine"), VineStrikes = Method(typeof(VinePull), "CreateAttack"), VineGoes = Method(typeof(VinePull), "Reset");
        private static readonly AccessTools.FieldRef<VinePull, Transform?> VineHolds = AccessTools.FieldRefAccess<VinePull, Transform?>("targetTrans");
        private static readonly AccessTools.FieldRef<VinePull, Vector3> VineEnd = AccessTools.FieldRefAccess<VinePull, Vector3>("targetPos");
        private static readonly AccessTools.FieldRef<VinePull, bool> VineIsLost = AccessTools.FieldRefAccess<VinePull, bool>("lostTarget"), VineIsSmall = AccessTools.FieldRefAccess<VinePull, bool>("isSmallVer"),
            VinePulls = AccessTools.FieldRefAccess<VinePull, bool>("pullAnimStarted"), VineIsOut = AccessTools.FieldRefAccess<VinePull, bool>("initialized");
        private static readonly AccessTools.FieldRef<VinePull, Animator> VinePicture = AccessTools.FieldRefAccess<VinePull, Animator>("anim");

        private static readonly Type Row = AccessTools.Inner(typeof(Player.TeleStrikeState), "TSHVars") ?? throw new MissingMemberException("TeleStrikeState", "TSHVars");
        private static readonly FieldInfo Rows = Field(typeof(Player.TeleStrikeState), "tshList"), RowBody = Field(Row, "atkObj"), RowClock = Field(Row, "stopwatchID"),
            RowFrom = Field(Row, "lastPos"), RowTo = Field(Row, "nextPos");
        private static readonly AccessTools.FieldRef<Player.TeleStrikeState, bool> HasHit = AccessTools.FieldRefAccess<Player.TeleStrikeState, bool>("targetHit"),
            HasStruck = AccessTools.FieldRefAccess<Player.TeleStrikeState, bool>("atkCompleted");

        private static MethodInfo Method(Type type, string name) => AccessTools.DeclaredMethod(type, name) ?? throw new MissingMethodException(type.Name, name);
        private static FieldInfo Field(Type type, string name) => AccessTools.Field(type, name) ?? throw new MissingFieldException(type.Name, name);

        private static void Patch(Harmony h)
        {
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(InReach), name);
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.TeleStrikeState), "OnEnter"), prefix: Own(nameof(StrikesBegin)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.TeleStrikeState), "Update"), prefix: Own(nameof(StrikesGoOn)), finalizer: Own(nameof(HasAsked)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.TeleStrikeState), "Update"), transpiler: Own(nameof(AsksEachClock)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.TeleStrikeState), "SpawnNewTeleStrike"), postfix: Own(nameof(StrikeMade)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.TeleStrikeState), "OnExit"), prefix: Own(nameof(StrikesEnd)));
            h.Patch(SetWave, postfix: Own(nameof(IceWaveMade)));
            h.Patch(MakeRock, postfix: Own(nameof(RockMade)));
            h.Patch(MakeVine, prefix: Own(nameof(VineBegins)), finalizer: Own(nameof(VineEnds)));
            h.Patch(AccessTools.DeclaredMethod(typeof(VinePull), "Initialize"), postfix: Own(nameof(VineMade)));
        }

        private static void OnSceneLoaded(string scene) => Clear();
        // A match in versus makes its wizards anew for each round and loads no scene (GoneThings).
        private static void ForgetGone()
        {
            for (int slot = 0; slot < _casts.GetLength(0); slot++)
                for (int kind = 0; kind < _casts.GetLength(1); kind++)
                    if (_casts[slot, kind] is Cast cast && GoneThings.IsGone(cast.Arcana)) _casts[slot, kind] = null;
            foreach (var cast in _casts) cast?.InReach.RemoveAll(target => target == null); // else they wait for the next cast of the same arcana
            if (_vines != null && GoneThings.IsGone(_vines.Arcana)) _vines = null;
        }

        private static void OnSessionEnd() => Clear();

        private static void Clear()
        {
            Array.Clear(_casts, 0, _casts.Length);
            _words.Clear();
            _vines = null;
            _lateRow = -1;
        }

        private static bool IsGuest => NetManager.IsConnected && !NetManager.IsHost;

        private static byte? KindOf(object who, string part) =>
            who is Player.TeleStrikeState ? part == Looks ? ShotTarget.Strike : (byte?)null : who is Player.SummonIceWaveState ? ShotTarget.Wave : who is Player.VinePullDash ? ShotTarget.Vine
            : who is Player.UseGraspingEarth ? ShotTarget.Rock : (byte?)null;

        private static ref Cast? Last(int slot, byte kind) => ref _casts[slot, kind - ShotTarget.Strike];

        /// <summary>A cast begins under the name of one that never was. The host's words are about this one, and its looks count from the first.</summary>
        internal static void NamedAgain(int slot, CastId cast)
        {
            for (int kind = 0; kind < _casts.GetLength(1); kind++)
                if (_casts[slot, kind] is Cast one && one.Id.Equals(cast)) _casts[slot, kind] = null;
        }

        private static Cast? Of(Player.SkillState arcana, byte kind)
        {
            int slot = arcana.parent == null ? -1 : arcana.parent.playerID;
            return slot >= 0 && slot < NetManager.MaxSlots && Last(slot, kind) is Cast cast && ReferenceEquals(cast.Arcana, arcana) ? cast : null;
        }

        private static Cast? Begin(Player.SkillState arcana, byte kind)
        {
            int slot = arcana.parent == null ? -1 : arcana.parent.playerID;
            if (!NetManager.IsConnected || slot < 0 || slot >= NetManager.MaxSlots) return null;
            return Last(slot, kind) = new Cast { Arcana = arcana, Kind = kind, Slot = (byte)slot };
        }

        // ---- the look ----

        /// <summary>Whether the host tells what this part of an attack finds in reach, also that it is nobody.</summary>
        internal static bool Tells(object who, string part) => KindOf(who, part) != null;

        /// <summary>From AttackDice.OneTarget, in the midst of the look: those in reach here, in the order in which they are taken. A guest's list becomes the host's if its word is here.</summary>
        internal static void Looked(object who, string part, List<GameObject> targets)
        {
            if (!NetManager.IsConnected || !(KindOf(who, part) is byte kind)) return;
            var arcana = (Player.SkillState)who;
            var cast = kind == ShotTarget.Strike ? Of(arcana, kind) ?? Begin(arcana, kind) : Begin(arcana, kind);
            if (cast == null) return;
            cast.Id = AttackDice.LastCast(cast.Slot, Array.IndexOf(arcana.parent.assignedSkills, arcana));
            cast.Number = AttackDice.CastNumber(arcana);
            int row = kind == ShotTarget.Strike ? Mathf.Max(0, RowNow((Player.TeleStrikeState)arcana)) : 0;
            if (kind == ShotTarget.Strike) TakeRows(cast, RowsOf((Player.TeleStrikeState)arcana));
            int look = StrikeRows.LookOf(row, LooksOf(cast, row), cast.RowCount);
            while (cast.Looks.Count <= row) cast.Looks.Add(0);
            cast.Looks[row]++;
            cast.LastLook = look;
            cast.WaitsFor = -1;
            cast.From = kind == ShotTarget.Wave || kind == ShotTarget.Rock ? arcana.parent.transform.position : arcana.parent.attackOriginTrans.position;
            cast.Way = Aim(arcana);
            cast.InReach = IsGuest ? new List<GameObject>(targets) : cast.InReach;
            if (IsGuest && _words.Take(kind, cast.Slot, cast.Number, look, Time.time) is List<ShotTarget> told) TakeTheHosts(cast, told, targets);
            else
            {
                int most = ReachWords.Most(kind);
                if (targets.Count > most) targets.RemoveRange(most, targets.Count - most);
                cast.Keys = targets.ConvertAll(KeyOf);
            }
            cast.Struck = targets.Count > 0;
            cast.Dice = Random.state;
            AttackDice.WhereItStands(out cast.Seed, out cast.Before);
            if (!NetManager.IsHost) return;
            foreach (var word in ReachWords.Tell(kind, cast.Slot, cast.Number, look, cast.Keys, targets.ConvertAll(target => Nameless.WayTo(cast.From, target)))) NetManager.SendMsg(MsgType.ShotTarget, ShotTargetWire.Write(word));
        }

        private static void TakeTheHosts(Cast cast, List<ShotTarget> told, List<GameObject> targets)
        {
            var here = new List<GameObject>(targets); // each is taken once
            targets.Clear();
            cast.Keys = told.ConvertAll(ReachWords.KeyOf);
            foreach (var word in told)
            {
                var target = TargetOf(word, cast.From, here);
                if (target != null) here.Remove(target);
                // A place in the list stays free for one that is gone here: the game leaves it out, and the others keep their numbers. A strike has only the one.
                if (target != null || cast.Kind != ShotTarget.Strike) targets.Add(target!);
            }
            if (told.Count == 0 && cast.Kind == ShotTarget.Strike && StrikeRows.EndsTheCast(cast.RowCount)) EndStrikes(cast);
        }

        private static int KeyOf(GameObject target)
        {
            if (target == null) return ReachWords.Unnumbered;
            var wizard = target.GetComponent<Player>();
            var id = target.GetComponentInParent<EnemyNetId>();
            return ReachWords.KeyOf(wizard != null ? wizard.playerID : -1, id != null ? id.Id : -1);
        }

        /// <param name="here">Those that this screen found, for one that has no number.</param>
        private static GameObject? TargetOf(ShotTarget word, Vector2 from, List<GameObject>? here)
        {
            if (ReachWords.KeyOf(word) == ReachWords.Unnumbered) return here == null ? null : Nameless.Find(ReachWords.WayOf(word), from, here);
            // Also one that has died since: the word can wait until the cast begins here, and with nobody a Tele Strike would be over.
            var target = ShotTargetSync.TargetOrFallen(word);
            return target == null ? null : target.gameObject;
        }

        // ---- the host's word ----

        /// <summary>Guest.</summary>
        internal static void Show(ShotTarget word)
        {
            if (!IsGuest || word.Caster >= NetManager.MaxSlots) return;
            _words.Hear(word, Time.time);
            // Before the cast began here, or before this look of it: it is taken as it looks.
            if (!(Last(word.Caster, word.Kind) is Cast cast) || cast.Number != word.Cast || cast.Arcana.parent == null) return;
            int look = word.Kind == ShotTarget.Strike ? word.Index : 0;
            // A strike that found nobody here ends the cast, and there is no further look. The host's goes on.
            if (LooksOf(cast, StrikeRows.RowOf(look, cast.RowCount)) <= StrikeRows.NthOf(look, cast.RowCount) && !HasEndedHere(cast) || !(_words.Take(cast.Kind, cast.Slot, cast.Number, look, Time.time) is List<ShotTarget> told)) return;
            if (cast.Kind == ShotTarget.Strike) SetStrike(cast, look, told);
            else if (cast.Kind == ShotTarget.Vine) SetVines(cast, told);
            else SetWaves(cast, told);
        }

        private static void Note(Cast cast, string what) =>
            ThrottledLog.Info("in-reach", $"[Reach] P{cast.Slot}: {cast.Arcana.skillID} found others in reach than the host's: {what}", burst: 5);

        // ---- Tele Strike ----

        private static void StrikesBegin(Player.TeleStrikeState __instance) => Begin(__instance, ShotTarget.Strike);

        private static void StrikeMade(Player.TeleStrikeState __instance, object __0, Vector3 __1)
        {
            if (!NetManager.IsConnected || !(Of(__instance, ShotTarget.Strike) is Cast cast) || !cast.Struck) return; // LateMeets makes some without a look
            cast.Struck = false;
            cast.Things.Add(new Made
            {
                Look = cast.LastLook, Key = cast.Keys.Count > 0 ? cast.Keys[0] : ReachWords.Unnumbered, Row = __0, Body = (GameObject)RowBody.GetValue(__0), At = __1, Since = Time.unscaledTime
            });
        }

        // As it ends the game draws a line of lightning from each strike to the wizard, from those that never came as well: their place is still 0, 0, so it flashed from the middle of
        // the map. In the game alone nothing hits the wizard out of its strikes. A guest's own cast ended by the host's blow, 13 ms after it had met somebody (moments-2 2026-12-31_23-54-18, 43.9 s).
        private static void StrikesEnd(Player.TeleStrikeState __instance)
        {
            var rows = RowsOf(__instance);
            if (rows == null) return;
            for (int i = rows.Count - 1; i >= 0; i--)
                if ((Vector2)RowTo.GetValue(rows[i]) == Vector2.zero) rows.RemoveAt(i);
        }

        // Guest. False: it is about to look, would find nobody and be over, but the host's may have found somebody.
        private static bool StrikesGoOn(Player.TeleStrikeState __instance)
        {
            if (!IsGuest || !HasHit(__instance) || HasStruck(__instance) || !(Of(__instance, ShotTarget.Strike) is Cast cast) || cast.IsOver) return true;
            int row = DueRow(__instance);
            if (row < 0) return true;
            int next = StrikeRows.LookOf(row, LooksOf(cast, row), Mathf.Max(1, RowsOf(__instance).Count));
            if (!ReachWords.WaitsForWord(AnyInReach(__instance, StrikeReach, true), AnyInReach(__instance, StrikeReach + ArcherRange.Doubt, false),
                _words.Has(ShotTarget.Strike, cast.Slot, AttackDice.CastNumber(__instance), next))) return true;
            if (cast.WaitsFor != next)
            {
                cast.WaitsFor = next;
                cast.WaitsUntil = 0f;
            }
            return !HostsWord.IsAwaited(ref cast.WaitsUntil, holdsWizard: true);
        }

        private static void TakeRows(Cast cast, IList rows)
        {
            cast.RowCount = Mathf.Max(1, rows.Count);
            if (cast.Rows.Length == rows.Count) return;
            cast.Rows = new object[rows.Count];
            rows.CopyTo(cast.Rows, 0);
        }

        private static IList RowsOf(Player.TeleStrikeState strikes) => (IList)Rows.GetValue(strikes);

        private static int LooksOf(Cast cast, int row) => row < cast.Looks.Count ? cast.Looks[row] : 0;

        // The first one that would look now, or -1.
        private static int DueRow(Player.TeleStrikeState strikes)
        {
            var rows = RowsOf(strikes);
            for (int i = 0; i < rows.Count; i++)
                if (ChaosStopwatch.entries.TryGetValue((int)RowClock.GetValue(rows[i]), out var clock) && clock.charges > 0) return i;
            return -1;
        }

        // Update asks the clock of each row, and looks and strikes for a row right after its clock said so.
        private static int _clock = -1, _lateRow = -1;

        private static StopwatchState AsksClock(int id, bool charges)
        {
            _clock = id;
            return ChaosStopwatch.CheckInterval(id, charges);
        }

        private static IEnumerable<CodeInstruction> AsksEachClock(IEnumerable<CodeInstruction> code)
        {
            var asks = AccessTools.Method(typeof(ChaosStopwatch), "CheckInterval", new[] { typeof(int), typeof(bool) });
            int found = 0;
            foreach (var one in code)
            {
                if (one.opcode == OpCodes.Call && Equals(one.operand, asks))
                {
                    found++;
                    one.operand = AccessTools.Method(typeof(InReach), nameof(AsksClock));
                }
                yield return one;
            }
            if (found != 1) throw new InvalidOperationException($"Tele Strike asks the clocks of its rows at {found} places, not at one");
        }

        /// <summary>Which row of the strikes looks or strikes now. -1: none of them, as for those that LateMeets makes.</summary>
        internal static int RowNow(object who)
        {
            if (!(who is Player.TeleStrikeState strikes)) return -1;
            if (_lateRow >= 0) return _lateRow;
            if (_clock < 0) return -1;
            var rows = RowsOf(strikes);
            for (int i = 0; i < rows.Count; i++)
                if ((int)RowClock.GetValue(rows[i]) == _clock) return i;
            return -1;
        }

        private static void HasAsked() => _clock = -1;

        /// <summary>A strike made up for later is one of this row, with the dice of its nth.</summary>
        internal static void AsStrikeOf(Player.TeleStrikeState strikes, int row, int nth, Action strike)
        {
            _lateRow = row;
            try { AttackDice.AsUse(strikes, StrikeRows.Key("SpawnNewTeleStrike", row), nth, strike); }
            finally { _lateRow = -1; }
        }

        // As the game asks. Whether a wall stands between is left out where the edge is asked for.
        private static bool AnyInReach(Player.TeleStrikeState strikes, float reach, bool inSight)
        {
            var wizard = strikes.parent;
            return Entity.GetAllTargetsInRange(GameController.enemies, wizard.transform.position, reach, false, wizard.playerSummonsList, wizard.gameObject, inSight, ChaosCollisions.layerUpperWall).Count > 0;
        }

        // The game goes on to the end by itself once no strike is to come.
        private static void EndStrikes(Cast cast)
        {
            cast.IsOver = true;
            foreach (object row in RowsOf((Player.TeleStrikeState)cast.Arcana)) ChaosStopwatch.Stop((int)RowClock.GetValue(row));
        }

        private static bool HasEndedHere(Cast cast) =>
            cast.Kind == ShotTarget.Strike && !cast.IsOver && cast.Looks.Exists(n => n > 0) && cast.Arcana is Player.TeleStrikeState strikes && HasHit(strikes) && HasStruck(strikes);

        /// <summary>Guest: the host's has found nobody more to strike in this cast.</summary>
        internal static bool AreStrikesOver(Player.TeleStrikeState strikes) => IsGuest && Of(strikes, ShotTarget.Strike)?.IsOver == true;

        private static void SetStrike(Cast cast, int look, List<ShotTarget> told)
        {
            if (told.Count == 0)
            {
                bool over = StrikeRows.EndsTheCast(cast.RowCount);
                if (over) EndStrikes(cast);
                var surplus = cast.Things.FindAll(one => over ? one.Look >= look : one.Look == look);
                if (surplus.Count > 0) Note(cast, $"nobody at look {look + 1}; {surplus.Count} strikes go out");
                foreach (var strike in surplus)
                {
                    cast.Things.Remove(strike);
                    GoOut(cast, strike);
                }
                return;
            }
            var one = cast.Things.Find(strike => strike.Look == look);
            int key = ReachWords.KeyOf(told[0]);
            if (one != null && one.Key == key || !(TargetOf(told[0], cast.From, cast.InReach) is GameObject target)) return;
            var entity = target.GetComponent<Entity>();
            if (entity == null || entity.hurtBoxTransform == null) return;
            if (one == null)
            {
                if (!HasEndedHere(cast)) return;
                // The row itself strikes: its line begins where its last one ended, up to 1.5 units beside whom that struck, and it strikes from the side that the host's does.
                int row = StrikeRows.RowOf(look, cast.RowCount);
                if (row >= cast.Rows.Length) return;
                cast.Things.Add(new Made { Look = look, Key = key, Row = cast.Rows[row], At = entity.hurtBoxTransform.position, Since = Time.unscaledTime });
                _lateRow = row;
                try { LateMeets.LateStrike((Player.TeleStrikeState)cast.Arcana, cast.Rows[row], entity.hurtBoxTransform.position); }
                finally { _lateRow = -1; }
                Note(cast, $"strike {look + 1} comes late, the cast is over here");
                return;
            }
            Vector2 aside = (Vector2)entity.hurtBoxTransform.position - one.At;
            one.Key = key;
            one.At += aside;
            if (one.Body != null) one.Body.transform.position += (Vector3)aside;
            // The line of the next strike begins where this one was, if there has been none since.
            if (!cast.Things.Exists(later => later.Look > look && ReferenceEquals(later.Row, one.Row))) RowTo.SetValue(one.Row, (Vector2)RowTo.GetValue(one.Row) + aside);
            else RowFrom.SetValue(one.Row, (Vector2)RowFrom.GetValue(one.Row) + aside);
            Note(cast, $"strike {look + 1} goes {aside.magnitude:0.0} units further");
        }

        private static void GoOut(Cast cast, Made one)
        {
            Component? it = one.It != null ? one.It : one.Body != null ? one.Body.transform : null;
            if (it == null) return; // it has ended by itself
            LateShots.TakeBack(cast.Slot, it, SyncRecorder.GameName(it), cast.Arcana.skillID, one.Since);
        }

        // ---- Ice Wave and Grasping Earth ----

        private static void IceWaveMade(Player.SummonIceWaveState __instance, Transform? __0) => WaveMade(__instance, ShotTarget.Wave, NewWave(__instance), __0);

        private static void RockMade(Player.UseGraspingEarth __instance, Entity? __0)
        {
            if (__0 != null) WaveMade(__instance, ShotTarget.Rock, NewRock(__instance), __0.transform);
        }

        private static void WaveMade(Player.SkillState arcana, byte kind, Wave wave, Transform? target)
        {
            if (!IsGuest || !(Of(arcana, kind) is Cast cast)) return;
            bool own = target == null || target == arcana.parent.transform; // the ring's
            cast.Things.Add(new Made { Look = cast.Things.Count, Key = own ? ReachWords.Unnumbered : KeyOf(target!.gameObject), It = wave, Since = Time.unscaledTime });
        }

        private static void SetWaves(Cast cast, List<ShotTarget> told)
        {
            var keys = told.ConvertAll(ReachWords.KeyOf);
            if (Same(keys, cast.Keys) && !keys.Contains(ReachWords.Unnumbered)) return;
            var inReach = new List<GameObject>(cast.InReach); // each is taken once
            var targets = told.ConvertAll(word =>
            {
                var target = TargetOf(word, cast.From, inReach);
                if (target != null) inReach.Remove(target);
                return target;
            });
            bool rocks = cast.Kind == ShotTarget.Rock;
            var here = cast.Things.ToArray();
            int[] match = ReachWords.Match(Array.ConvertAll(here, one => one.Key), keys, cast.Keys.Count > 0, !rocks);
            int all = rocks ? told.Count : ReachWords.Waves(told.Count);
            if (!Same(keys, cast.Keys)) Note(cast, $"{told.Count} and not {cast.Keys.Count}; there were {here.Length} waves, and {all} belong there");
            cast.Keys = keys;
            cast.Things.Clear();
            for (int i = 0; i < match.Length; i++)
            {
                if (match[i] < 0) continue;
                var one = here[match[i]];
                cast.Things.Add(one);
                one.Look = i;
                if (one.It == null) continue;
                WavesMeet.Renumber((Wave)one.It, cast.Arcana, i);
                if ((one.Key != keys[i] || keys[i] == ReachWords.Unnumbered) && targets[i] is GameObject target && target != null) Hunts((Wave)one.It) = target.transform;
                one.Key = keys[i];
            }
            foreach (var one in here)
                if (!cast.Things.Contains(one)) GoOut(cast, one);
            if (!AttackDice.LastCast(cast.Slot, cast.Id.Skill).Equals(cast.Id)) return; // it has cast anew since, and that cast's waves have those numbers
            InItsForm(cast, () =>
            {
                for (int i = 0; i < all; i++)
                {
                    // The same rolls as the game's, in the same order.
                    Vector2 way = told.Count == 0 && !rocks ? Globals.GetRotatedCircleVector(ReachWords.WavesOfNobody, i, cast.Way) : cast.Way;
                    Vector2 at = told.Count == 0 || i == 0 || rocks ? cast.From : cast.From + Random.insideUnitCircle.normalized;
                    if (i < match.Length && match[i] >= 0) continue;
                    var target = told.Count == 0 ? cast.Arcana.parent.gameObject : targets[i];
                    if (target != null) MakeLate(cast, i, at, way, target);
                }
            });
        }

        private static void MakeLate(Cast cast, int nth, Vector2 at, Vector2 way, GameObject target)
        {
            Wave wave;
            if (cast.Arcana is Player.UseGraspingEarth earth)
            {
                var entity = target.GetComponent<Entity>();
                if (entity == null) return;
                MakeRock.Invoke(earth, new object[] { entity });
                wave = NewRock(earth);
                wave.transform.position = new Vector3(at.x, at.y, wave.transform.position.z); // its wizard may have gone on
            }
            else
            {
                MakeWave.Invoke(cast.Arcana, new object[] { at, way });
                SetWave.Invoke(cast.Arcana, new object[] { target.transform });
                wave = NewWave((Player.SummonIceWaveState)cast.Arcana);
            }
            cast.Things[cast.Things.Count - 1].Look = nth;
            WavesMeet.Renumber(wave, cast.Arcana, nth);
            AttackDice.Give(wave, AttackRolls.OfThing(cast.Seed, cast.Before + nth).Seed); // its pieces roll as the host's
        }

        // The arcana may be in another form by now.
        private static void InItsForm(Cast cast, Action what)
        {
            var arcana = cast.Arcana;
            bool signature = arcana.isUltimate;
            int level = arcana.currentLevel;
            Vector2 aim = Aim(arcana);
            var dice = Random.state;
            bool waves = cast.Kind == ShotTarget.Wave;
            if (waves)
            {
                arcana.isUltimate = true;
                arcana.SetSkillLevel(2);
            }
            Aim(arcana) = cast.Way;
            Random.state = cast.Dice;
            try { what(); }
            finally
            {
                Random.state = dice;
                Aim(arcana) = aim;
                if (waves)
                {
                    arcana.SetSkillLevel(level);
                    arcana.isUltimate = signature;
                }
            }
        }

        private static bool Same(List<int> a, List<int> b)
        {
            if (a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++)
                if (a[i] != b[i]) return false;
            return true;
        }

        // ---- Vine Pull Dash ----

        private static void VineBegins(Player.VinePullDash __instance)
        {
            if (!NetManager.IsConnected) return;
            _vines = IsGuest ? Of(__instance, ShotTarget.Vine) : null;
        }

        private static void VineEnds() => _vines = null;

        private static void VineMade(VinePull __instance)
        {
            if (!IsGuest) return;
            // The pool gives out again what an earlier cast has used.
            foreach (var cast in _casts) cast?.Things.RemoveAll(one => ReferenceEquals(one.It, __instance));
            if (_vines == null) return;
            int nth = _vines.Things.Count;
            _vines.Things.Add(new Made { Look = nth, Key = VineHolds(__instance) is Transform held && held != null ? KeyOf(held.gameObject) : ReachWords.Unnumbered, It = __instance, Since = Time.unscaledTime });
        }

        private static void SetVines(Cast cast, List<ShotTarget> told)
        {
            var keys = told.ConvertAll(ReachWords.KeyOf);
            if (Same(keys, cast.Keys)) return;
            Note(cast, $"{told.Count} and not {cast.Keys.Count}");
            cast.Keys = keys;
            int all = ReachWords.Vines(told.Count);
            foreach (var surplus in cast.Things.FindAll(one => one.Look >= all))
            {
                cast.Things.Remove(surplus);
                if (surplus.It != null && VineIsOut((VinePull)surplus.It)) VineGoes.Invoke(surplus.It, null);
            }
            InItsForm(cast, () =>
            {
                for (int i = 0; i < all; i++)
                {
                    // The game's vines take hold of enemies only.
                    var enemy = i < told.Count && TargetOf(told[i], cast.From, null) is GameObject target ? target.GetComponentInParent<Enemy>() : null;
                    Transform? holds = enemy != null ? enemy.hurtBoxTransform : null;
                    int key = holds != null ? keys[i] : ReachWords.Unnumbered;
                    Vector2 end = holds != null ? (Vector2)holds.position : VinePull.GetRandVineTargetPos(cast.From, cast.Way);
                    var one = cast.Things.Find(vine => vine.Look == i);
                    if (one != null) TurnVine(one, key, holds, end);
                    else if (i >= cast.Things.Count) MakeVine.Invoke(cast.Arcana, new object?[] { cast.Arcana.parent.attackOriginTrans, holds, holds != null ? Vector2.zero : end });
                }
            });
        }

        // It stays the same vine: a new one would show another beside it.
        private static void TurnVine(Made one, int key, Transform? holds, Vector2 end)
        {
            var vine = one.It as VinePull;
            if (vine == null || !VineIsOut(vine)) return; // it is back in the pool
            if (holds == null && VineIsLost(vine))
            {
                VineEnd(vine) = end;
                return;
            }
            if (holds != null && one.Key == key) return;
            one.Key = key;
            VineHolds(vine) = holds;
            VineIsLost(vine) = VineIsSmall(vine) = holds == null;
            VineEnd(vine) = end;
            VinePulls(vine) = false;
            VinePicture(vine).Play(holds == null ? "SpawnSmall" : "Spawn", -1, 0f);
            if (holds != null) VineStrikes.Invoke(vine, null);
        }
    }
}
