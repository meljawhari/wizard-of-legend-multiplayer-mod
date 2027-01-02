using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Phantom knights and homing missiles go for the nearest enemy, and each screen asked for itself: with two enemies
    // about equally near they chose differently. Those of a cast are numbered, and the host says whom each goes for.
    // A guest's own ones start at once with their own choice and turn when the host's is another. The damage is the
    // host's in any case. Where the runs of the knights end: KnightRuns.
    // The ultimate makes missiles for three seconds, one every 0.125 s while fewer than seven circle the wizard. How many that
    // are depends on the frame rate and on when each flew off, so one could hit that a guest never saw. The seven of the first circle
    // every screen makes for itself. Of each one after that the host tells, and a guest makes it then and there: with its own count, one that flew off
    // sooner on a guest was replaced by one that the host never had, for 0.9 s (moments-random 2026-12-28_12-35-13, 124.7 s). When the
    // host's cloud ends it says how many there were; a guest makes the missing ones then, and those too many go out.
    [ModFeature]
    internal static class ShotTargetSync
    {
        private const float WordSec = 1f; // the host's word for one that this screen has not made yet waits this long

        private sealed class Shot
        {
            public Component It = null!;
            public byte Caster, Kind, Index;
            public ushort Cast;
            public float At;
            public Entity? Told; // guest: the host's choice
            public int ToldFor;  // a knight: how many strikes were to come on the host as it chose
            public bool FoundNone; // guest: a missile whose host's found nobody and flies on
        }

        private static readonly List<Shot> _shots = new List<Shot>(); // oldest first
        private static readonly EarlyNews<ShotTarget> _early = new EarlyNews<ShotTarget>(WordSec, 32);
        private static readonly byte[] _next = new byte[(ShotTarget.CloudMissile + 1) * NetManager.MaxSlots]; // by kind and caster

        private sealed class Cloud
        {
            public Player.SummonHomingMissilesState Arcana = null!;
            public CastId Cast;
            public CloudCount Count;
            public HostsCount Host; // guest: how many the host's had
            public bool Over, Ended;
        }
        private static readonly Cloud?[] _clouds = new Cloud?[NetManager.MaxSlots]; // the last one of each wizard
        private static readonly List<ShotTarget> _madeThere = new List<ShotTarget>(); // guest: the host's last words of a cloud's missiles, oldest first
        private const int WordsKept = 64; // four clouds make fewer that a guest can still miss
        private static readonly CastId[] _refused = new CastId[NetManager.MaxSlots]; // guest: the host's wizard was hit out of it

        private static int _knightsOf = -1; // the slot whose cast makes knights right now
        private static ushort _knightsCast;

        private static readonly AccessTools.FieldRef<PhantomKnight, Entity?> KnightTarget = AccessTools.FieldRefAccess<PhantomKnight, Entity?>("targetEntity");
        private static readonly AccessTools.FieldRef<PhantomKnight, bool> Arrived = AccessTools.FieldRefAccess<PhantomKnight, bool>("moveDone");
        private static readonly AccessTools.FieldRef<HomingMissile, TargetInfo?> MissileTarget = AccessTools.FieldRefAccess<HomingMissile, TargetInfo?>("closestTargetInfo");
        private static readonly AccessTools.FieldRef<HomingMissile, bool> Homes = AccessTools.FieldRefAccess<HomingMissile, bool>("isHoming");
        private static readonly AccessTools.FieldRef<HomingMissile, bool> Orbits = AccessTools.FieldRefAccess<HomingMissile, bool>("orbitMode");

        private static readonly AccessTools.FieldRef<HomingMissile, Movement> Moves = AccessTools.FieldRefAccess<HomingMissile, Movement>("movement");
        private static readonly AccessTools.FieldRef<Movement, bool> Clockwise = AccessTools.FieldRefAccess<Movement, bool>("orbitClockwise");
        private const float LeastFlightSec = 0.05f;

        // It has touched somebody and flies straight on (HomingMissile.OnTargetHit). The game has a field "targetHit" too and never sets it. Asked for that, a
        // guest's missile that struck before the host's word was sent at its target once more, touched it no second time and hung in it until its time was up:
        // ten burst in one place, and the host's in a ring 9 units wide (moments-random 2026-12-29_01-12-12, 117.4 s).
        private static bool HasStruck(HomingMissile missile) => !Homes(missile) && !Orbits(missile);

        private static readonly AccessTools.FieldRef<Player.SummonHomingMissilesState, HomingMissile> Made =
            AccessTools.FieldRefAccess<Player.SummonHomingMissilesState, HomingMissile>("currentHM");

        private static readonly AccessTools.FieldRef<Player.SummonHomingMissilesState, ChaosQuickStopwatch> CloudClock =
            AccessTools.FieldRefAccess<Player.SummonHomingMissilesState, ChaosQuickStopwatch>("durationStopwatch");
        private static readonly AccessTools.FieldRef<Player.SummonHomingMissilesState, int> Seed =
            AccessTools.FieldRefAccess<Player.SummonHomingMissilesState, int>("seedValue");
        private static readonly AccessTools.FieldRef<Player.SummonHomingMissilesState, int> Most =
            AccessTools.FieldRefAccess<Player.SummonHomingMissilesState, int>("spawnCount");
        private static readonly MethodInfo MakeMissile = AccessTools.DeclaredMethod(typeof(Player.SummonHomingMissilesState), "CreateHomingMissile");
        private const int CirclePlaces = 6; // as the game spreads them
        private const int GoesOnStep = 3;   // of the cloud's coroutine: the first circle is there, one after another follows
        private const int BeginsStep = 1;   // a new cloud, or a circle more and more time for the one that is there
        private static bool _steps;         // host: the cloud is at that step right now
        private static FieldInfo _cloudOf = null!, _cloudStep = null!;

        /// <summary>Guest: the host has said whom this one goes for.</summary>
        internal static bool HasWord(Component it) => Of(it)?.Told != null;

#if DEBUG
        internal static readonly int[] Removed = new int[NetManager.MaxSlots]; // for missile-cloud
        internal static bool HomesNow(HomingMissile missile) => Homes(missile);

        /// <summary>Where on its circle this one was, in radians, when the host's clock stood at 0; the same on every screen at any time. Null: it circles no more.</summary>
        internal static float? CircleOf(HomingMissile missile)
        {
            if (missile == null || !Orbits(missile)) return null;
            var moves = Moves(missile);
            double way = moves.orbitAngle - (Clockwise(moves) ? 1.0 : -1.0) * moves.orbitSpeed * (HostNowMs / 1000.0), round = 2 * System.Math.PI;
            return (float)(way - round * System.Math.Floor(way / round));
        }

        internal static int MissilesOf(int slot) => _next[Counter(ShotTarget.CloudMissile, slot)];
#endif

        private static readonly MethodInfo StartHoming = AccessTools.DeclaredMethod(typeof(HomingMissile), "StartHoming");

        private static void Init(BepInEx.Configuration.ConfigFile cfg) =>
            NetManager.Handle(MsgType.ShotTarget, (from, data) =>
            {
                var word = ShotTargetWire.Read(data);
                if (word.Kind == ShotTarget.CloudOver || word.Kind == ShotTarget.CloudMade) HearCloud(word);
                else if (word.Kind == ShotTarget.KnightRun) KnightRuns.Show(word, NetManager.HeardAtMs);
                else if (word.Kind == ShotTarget.KnightOver) KnightRuns.HostsIsOver(word, NetManager.HeardAtMs);
                else if (word.Kind == ShotTarget.KnightSide) KnightRuns.HostsSide(word, NetManager.HeardAtMs);
                else if (word.Kind == ShotTarget.FanOver) FanShots.HostsBallOver(word);
                else if (word.Kind == ShotTarget.FanStream) FanShots.HostsBoltStreamed(word);
                else if (word.Kind == ShotTarget.FanBack) FanLightning.HostsBoltStreamed(word);
                else if (word.Kind == ShotTarget.Bomb || word.Kind == ShotTarget.Dragon || word.Kind == ShotTarget.BombBursts) HunterSync.Show(word);
                else if (word.Kind == ShotTarget.WaveHunts) EarthWaves.Show(word);
                else if (word.Kind >= ShotTarget.Lancer && word.Kind <= ShotTarget.Orb) PhantomTargetSync.Show(word);
                else if (word.Kind == ShotTarget.Mage) PhantomMages.Show(word);
                else if (word.Kind == ShotTarget.Clone || word.Kind == ShotTarget.CloneStop) CloneDashes.Show(word);
                else if (word.Kind >= ShotTarget.Strike && word.Kind <= ShotTarget.Rock) InReach.Show(word);
                else Show(word);
            });

        private static void Patch(Harmony h)
        {
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(ShotTargetSync), name);
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.UsePhantomKnights), "ExecuteSkill"), prefix: Own(nameof(KnightsBegin)), finalizer: Own(nameof(KnightsMade)));
            h.Patch(AccessTools.DeclaredMethod(typeof(PhantomKnight), "Awake"), postfix: Own(nameof(Knight)));
            h.Patch(AccessTools.DeclaredMethod(typeof(PhantomKnight), "AquireTarget"), prefix: Own(nameof(KnightAsks)), postfix: Own(nameof(KnightChose)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.SummonHomingMissilesState), "OnEnter"), prefix: Own(nameof(MissilesBegin)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.SummonHomingMissilesState), "CreateHomingMissile"), postfix: Own(nameof(Missile)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.SummonHomingMissilesState), "ResetList"), postfix: Own(nameof(CloudBegins)));
            var cloud = TutorialSync.MoveNextOf(typeof(Player.SummonHomingMissilesState), "<CreateHomingCloud>");
            _cloudOf = AccessTools.Field(cloud.DeclaringType, "$this");
            _cloudStep = AccessTools.Field(cloud.DeclaringType, "$PC") ?? throw new System.MissingFieldException(cloud.DeclaringType.Name, "$PC");
            h.Patch(cloud, prefix: Own(nameof(CloudGoesOn)), postfix: Own(nameof(CloudStep)));
            h.Patch(AccessTools.DeclaredMethod(typeof(HomingMissile), "StartHoming"), prefix: Own(nameof(MissileStarts)), postfix: Own(nameof(MissileChose)));
        }

        private static void OnSessionEnd()
        {
            _shots.Clear();
            _early.Clear();
            _madeThere.Clear();
            _knightsOf = -1;
            _steps = false;
            System.Array.Clear(_clouds, 0, _clouds.Length);
            System.Array.Clear(_refused, 0, _refused.Length);
        }

        // The wizard, or what it made, went with its floor, and nobody asks for it again. Named here it would stay in memory with all that hangs on it.
        private static void ForgetGone()
        {
            _shots.RemoveAll(s => s.It == null);
            for (int slot = 0; slot < _clouds.Length; slot++)
                if (_clouds[slot] is Cloud cloud && cloud.Arcana.parent == null) _clouds[slot] = null;
        }

        private static bool IsGuest => NetManager.IsConnected && !NetManager.IsHost;
        private static int Counter(byte kind, int caster) => kind * NetManager.MaxSlots + caster;

        private static Shot? Of(Component it) => _shots.Find(s => ReferenceEquals(s.It, it));

        private static void Add(Component it, byte kind, int caster, ushort cast = 0)
        {
            _shots.RemoveAll(s => s.It == null || ReferenceEquals(s.It, it));
            if (!NetManager.SessionActive || caster < 0 || caster >= NetManager.MaxSlots) return;
            var shot = new Shot { It = it, Caster = (byte)caster, Kind = kind, Cast = cast, Index = _next[Counter(kind, caster)]++, At = Time.unscaledTime };
            _shots.Add(shot);
            if (IsGuest && it is PhantomKnight made) KnightRuns.Follow(made, shot.Caster, shot.Cast, shot.Index);
            TakeEarly(it, kind, shot);
            if (IsGuest && it is PhantomKnight) KnightRuns.HearEarly(shot.Caster, shot.Cast, shot.Index); // after whom it goes for
        }

        private static void TakeEarly(Component it, byte kind, Shot shot)
        {
            if (!_early.TryTake(Time.time, word => word.Kind == kind && word.IsAbout(shot.Caster, shot.Cast, shot.Index), out var told)) return;
            shot.Told = it is PhantomKnight ? TargetOrFallen(told) : TargetOf(told);
            shot.FoundNone = it is HomingMissile && told.Target == ShotTarget.Nobody;
            shot.ToldFor = told.Round;
            // A knight keeps a target that it has; a missile takes the host's when it starts.
            if (it is PhantomKnight knight && shot.Told != null) KnightTarget(knight) = shot.Told;
        }

        private static void KnightsBegin(Player.UsePhantomKnights __instance)
        {
            _knightsOf = __instance.parent.playerID;
            _knightsCast = AttackDice.CastNumber(__instance);
            if (_knightsOf >= 0 && _knightsOf < NetManager.MaxSlots) _next[Counter(ShotTarget.Knight, _knightsOf)] = 0;
        }

        private static void KnightsMade() => _knightsOf = -1;

        private static void Knight(PhantomKnight __instance)
        {
            if (_knightsOf >= 0) Add(__instance, ShotTarget.Knight, _knightsOf, _knightsCast);
        }

        private static void KnightAsks(PhantomKnight __instance, out bool __state)
        {
            __state = KnightTarget(__instance) == null;
            if (__state && IsGuest && Of(__instance)?.Told is Entity told && told != null) KnightTarget(__instance) = told;
        }

        /// <summary>Guest: a run of this knight is over. The host's choice for the next ones, if it came before that.</summary>
        internal static void TurnsNow(PhantomKnight knight)
        {
            var shot = Of(knight);
            if (shot?.Told != null && !SharedRun.ChoosesLater(KnightRuns.ToCome(knight), shot.ToldFor)) KnightTarget(knight) = shot.Told;
        }

        private static void KnightChose(PhantomKnight __instance, bool __state)
        {
            var target = KnightTarget(__instance);
            if (__state && target != null && NetManager.IsHost) Tell(__instance, target);
        }

#if DEBUG
        /// <summary>Host, for shots-apart: as when its target is gone and it looks for another.</summary>
        internal static void ChooseAnew(PhantomKnight knight, Entity target)
        {
            KnightTarget(knight) = target;
            Tell(knight, target);
        }
#endif

        private static void MissilesBegin(Player.SummonHomingMissilesState __instance)
        {
            int caster = __instance.parent.playerID;
            if (caster >= 0 && caster < NetManager.MaxSlots) _next[Counter(ShotTarget.Missile, caster)] = 0;
        }

        // Not "isUltimate" for those of a cloud: a normal cast can follow while it still runs.
        private static void Missile(Player.SummonHomingMissilesState __instance, bool __2)
        {
            int caster = __instance.parent.playerID;
            Add(Made(__instance), __2 ? ShotTarget.CloudMissile : ShotTarget.Missile, caster, __2 ? CloudOf(caster)?.Count.First ?? 0 : AttackDice.CastNumber(__instance));
            if (__2 && IsGuest && CloudOf(caster) is Cloud cloud && cloud.Host.IsKnown && !_adding) Settle(caster, cloud);
            if (__2 && _steps && NetManager.IsConnected && NetManager.IsHost && CloudOf(caster) is Cloud mine) NetManager.SendMsg(MsgType.ShotTarget, ShotTargetWire.Write(new ShotTarget
                { Caster = (byte)caster, Kind = ShotTarget.CloudMade, Cast = mine.Count.First, EnemyId = mine.Count.Last, AtLast = mine.Count.AtLast, Index = _next[Counter(ShotTarget.CloudMissile, caster)], Round = (byte)(Seed(__instance) % CirclePlaces), Target = (byte)caster, HostMs = (int)HostNowMs }));
        }

        // ---- the cloud ----

        private static bool _adding;

        private static Cloud? CloudOf(int slot) => slot >= 0 && slot < _clouds.Length ? _clouds[slot] : null;

        /// <summary>Guest: the host's cloud is over, and this one has as many. For missile-cloud.</summary>
        internal static bool HasAllOfTheHosts(int slot) =>
            CloudOf(slot) is Cloud cloud && cloud.Over && cloud.Host.IsKnown && cloud.Host.Missing(_next[Counter(ShotTarget.CloudMissile, slot)]) == 0;

        /// <summary>This arcana makes missiles that go on after a blow.</summary>
        internal static bool IsCloud(Player.SkillState arcana) => arcana is Player.SummonHomingMissilesState missiles && CloudClock(missiles).IsRunning;

        /// <summary>This cast has begun a cloud here.</summary>
        internal static bool HasCloud(int slot, CastId cast) =>
            CloudOf(slot) is Cloud cloud && cloud.Cast.Equals(cast) || cast.IsKnown && slot < _clouds.Length && StartsCloud(slot, cast);

        // Its first missiles come two frames after the arcana went off.
        private static bool StartsCloud(int slot, CastId cast) =>
            GameController.playerScripts[slot].assignedSkills[cast.Skill] is Player.SummonHomingMissilesState arcana && arcana.isUltimate && arcana.skillExecuted;

        private static void CloudBegins(Player.SummonHomingMissilesState __instance)
        {
            int caster = __instance.parent.playerID;
            if (!NetManager.SessionActive || caster < 0 || caster >= _clouds.Length) return;
            _next[Counter(ShotTarget.CloudMissile, caster)] = 0;
            int skill = System.Array.IndexOf(__instance.parent.assignedSkills, __instance);
            var cast = AttackDice.LastCast(caster, skill);
            _clouds[caster] = new Cloud { Arcana = __instance, Cast = cast, Count = CloudCount.BeganBy(HunterNumbers.Cast(cast.Press, cast.Number)), Ended = cast.IsKnown && cast.Equals(_refused[caster]) };
        }

        // __state: how many circle at most, while a guest's cloud must make none by itself; else -1.
        private static bool CloudGoesOn(object __instance, ref bool __result, out int __state)
        {
            __state = -1;
            _steps = false;
            if (!(CloudOf(__instance) is Cloud cloud)) return true;
            if (!cloud.Ended)
            {
                int step = (int)_cloudStep.GetValue(__instance);
                if (step == BeginsStep && CloudClock(cloud.Arcana).IsRunning)
                {
                    int caster = cloud.Arcana.parent.playerID;
                    cloud.Count.GoesOnBy(AttackDice.CastNumber(cloud.Arcana), _next[Counter(ShotTarget.CloudMissile, caster)]);
                    cloud.Host = default(HostsCount); // it was over there, and is not any more
                }
                _steps = step == GoesOnStep;
                if (!_steps || !IsGuest) return true;
                __state = Most(cloud.Arcana);
                Most(cloud.Arcana) = 0;
                return true;
            }
            // The first step of a later cast. What the refused one had is over, and must not end this one: its own begins a step later
            // (CloudBegins). Without this the next signature made no missile on any guest's screen, while the host's made ten
            // (refused-sweep-fire 2026-12-28_09-25-37, 96.7 s).
            if ((int)_cloudStep.GetValue(__instance) == 0)
            {
                _clouds[cloud.Arcana.parent.playerID] = null;
                return true;
            }
            __result = false;
            return false;
        }

        private static Cloud? CloudOf(object steps)
        {
            var arcana = (Player.SummonHomingMissilesState)_cloudOf.GetValue(steps);
            var cloud = CloudOf(arcana.parent.playerID);
            return cloud != null && ReferenceEquals(cloud.Arcana, arcana) ? cloud : null;
        }

        private static void CloudStep(object __instance, bool __result, int __state)
        {
            _steps = false;
            if (__state >= 0) Most((Player.SummonHomingMissilesState)_cloudOf.GetValue(__instance)) = __state;
            // A second ultimate only makes the first one's cloud last longer, and its own steps end at once.
            if (__result || !NetManager.IsConnected || !(CloudOf(__instance) is Cloud cloud) || cloud.Ended || cloud.Over || CloudClock(cloud.Arcana).IsRunning) return;
            cloud.Over = true;
            int caster = cloud.Arcana.parent.playerID;
            if (IsGuest) Settle(caster, cloud);
            else NetManager.SendMsg(MsgType.ShotTarget, ShotTargetWire.Write(new ShotTarget
                { Caster = (byte)caster, Kind = ShotTarget.CloudOver, Cast = cloud.Count.First, EnemyId = cloud.Count.Last, AtLast = cloud.Count.AtLast, Index = _next[Counter(ShotTarget.CloudMissile, caster)], Target = (byte)caster }));
        }

        internal static long HostNowMs => NetManager.LocalClockMs + NetManager.HostClockOffsetMs;

#if DEBUG
        /// <summary>Guest, for missile-cloud: true: the test keeps this word back and gives it to HearCloud later, as a line does that loses one.</summary>
        internal static System.Predicate<ShotTarget>? KeepsBack;
#endif

        internal static void HearCloud(ShotTarget word)
        {
#if DEBUG
            if (KeepsBack != null && KeepsBack(word)) return;
#endif
            if (word.Kind == ShotTarget.CloudOver) HostsCloudOver(word);
            else HostsCloudMade(word);
        }

        private static void HostsCloudOver(ShotTarget word)
        {
            var cloud = CloudOf(word.Caster);
            if (cloud == null || cloud.Ended || !(cloud.Count.InOwn(word.Cast, word.EnemyId, word.AtLast, word.Index) is int total)) return;
            cloud.Host.HostHad(total);
            Settle(word.Caster, cloud);
        }

        // One that comes before this screen's cloud has begun is made up for by a later one, or at the end: then by its own word (Make).
        private static void HostsCloudMade(ShotTarget word)
        {
            if (_madeThere.Count >= WordsKept) _madeThere.RemoveAt(0);
            _madeThere.Add(word);
            if (!(CloudOf(word.Caster) is Cloud cloud) || cloud.Ended || !(cloud.Count.InOwn(word.Cast, word.EnemyId, word.AtLast, word.Index) is int total)) return;
            var made = new HostsCount();
            made.HostHad(total);
            Make(word.Caster, cloud, made.Missing(_next[Counter(ShotTarget.CloudMissile, word.Caster)]), word.Round, ShotTargetWire.BehindSec(word.HostMs, HostNowMs));
        }

        // Guest: as many as the host's cloud had.
        private static void Settle(int caster, Cloud cloud)
        {
            int here = _next[Counter(ShotTarget.CloudMissile, caster)];
            if (cloud.Host.TooMany(here) > 0) GoOut(caster, cloud, cloud.Host.Total, "the host's cloud had fewer");
            int missing = cloud.Host.Missing(here);
            if (!cloud.Over || missing == 0 || !Make(caster, cloud, missing, Seed(cloud.Arcana) + missing)) return;
            Plugin.Log.LogInfo($"[Shots] P{caster}: the host's cloud had {cloud.Host.Total} missiles, the missing ones are made here now");
        }

        /// <param name="place">In the circle, of the last one.</param>
        // Each goes by the word about just that one, if there was one. Those made up for later, at the cloud's end most of all, began at the start of the circle until 29 December,
        // however long ago the host had made them.
        /// <param name="behind">For one without a word of its own. So many seconds ago the host made it. Its missile has gone round since, 150 degrees a second: with a word that was lost and
        /// sent again, 0.56 s late, the guest's burst 3.5 units away from it (missile-cloud 2026-12-29_15-41-45, 26.5 s).</param>
        private static bool Make(int caster, Cloud cloud, int missing, int place, float behind = 0f)
        {
            var wizard = cloud.Arcana.parent;
            if (missing == 0 || wizard == null || !wizard.gameObject.activeInHierarchy || LoadingScreen.loading) return false;
            _adding = true;
            try
            {
                for (; missing > 0; missing--)
                {
                    Vector2 at = wizard.attackOriginTrans.position;
                    var own = ShotTargetWire.AboutMissile(_madeThere, (byte)caster, cloud.Count, _next[Counter(ShotTarget.CloudMissile, caster)] + 1);
                    float since = own is ShotTarget word ? ShotTargetWire.BehindSec(word.HostMs, HostNowMs) : behind;
                    MakeMissile.Invoke(cloud.Arcana, new object[] { at, Globals.GetCirclePositionVector(CirclePlaces, own?.Round ?? place - missing + 1), true });
                    if (since > 0f && Made(cloud.Arcana) is HomingMissile late && late != null) CatchUp(late, since);
                }
            }
            finally { _adding = false; }
            return true;
        }

        // Guest: as far round its wizard as one that has flown for so long, and it goes out as much sooner. Its flight begins with its first picture.
        private static void CatchUp(HomingMissile missile, float behind)
        {
            var moves = Moves(missile);
            moves.InitOrbitAngle(moves.orbitAngle + (Clockwise(moves) ? behind : -behind) * moves.orbitSpeed, Clockwise(moves));
            missile.flyTime = Mathf.Max(LeastFlightSec, missile.flyTime - behind);
        }

        /// <summary>Guest: a cast begins under the name of one that never was, and has a cloud.</summary>
        internal static void NamedAgain(int slot, CastId cast)
        {
            if (_refused[slot].Equals(cast)) _refused[slot] = default(CastId);
        }

        /// <summary>Guest: a blow hit the host's wizard out of this cast before its cloud began.</summary>
        internal static void EndCloud(int caster, CastId cast)
        {
            _refused[caster] = cast;
            if (!(CloudOf(caster) is Cloud cloud) || cloud.Ended || !cloud.Cast.Equals(cast)) return;
            cloud.Ended = true;
            CloudClock(cloud.Arcana).IsRunning = false;
            var hud = cloud.Arcana.parent.hud;
            if (hud != null && hud.castBar != null) hud.castBar.EndCast();
            GoOut(caster, cloud, 0, "the host's wizard was hit before its cloud began");
        }

        private static void GoOut(int caster, Cloud cloud, int from, string why)
        {
            foreach (var shot in _shots.FindAll(s => s.Caster == caster && s.Kind == ShotTarget.CloudMissile && s.Cast == cloud.Count.First && s.Index >= from))
            {
                _shots.Remove(shot);
#if DEBUG
                Removed[caster]++;
#endif
                if (HostsWord.GoOut(shot.It as HomingMissile, caster, Time.unscaledTime - shot.At))
                    Plugin.Log.LogInfo($"[Shots] P{caster}: a homing missile goes out, {why}");
            }
        }

        private static void MissileStarts(HomingMissile __instance)
        {
            var told = IsGuest ? Of(__instance)?.Told : null;
            if (told != null) MissileTarget(__instance) = Entity.GetTargetInfoFromObject(told.gameObject, 0f);
        }

        private static void MissileChose(HomingMissile __instance)
        {
            var shot = Of(__instance);
            if (shot == null) return;
            var target = MissileTarget(__instance)?.entity;
            if (!NetManager.IsHost)
            {
                if (shot.FoundNone) MissileTarget(__instance) = null;
            }
            else if (target != null) Tell(__instance, target);
            else TellNobody(shot.Caster, shot.Kind, shot.Index, 0, shot.Cast);
        }

        private static void Tell(Component it, Entity target)
        {
            var shot = Of(it);
            if (shot != null) Tell(shot.Caster, shot.Kind, shot.Index, it is PhantomKnight knight ? (byte)KnightRuns.ToCome(knight) : (byte)0, target, shot.Cast);
        }

        /// <param name="round">0, or which of its picks: a phantom picks again and again. A knight: how many strikes are still to come.</param>
        /// <param name="place">An orb: where it is and which way it goes. A lancer: where it jumps to. An archer: where it stands.</param>
        internal static void Tell(byte caster, byte kind, byte index, byte round, Entity target, ushort cast = 0, ShotTarget place = default(ShotTarget))
        {
            var wizard = target as Player;
            var enemy = target.GetComponent<EnemyNetId>();
            if (wizard == null && enemy == null) return; // a crate: every screen has its own
            NetManager.SendMsg(MsgType.ShotTarget, ShotTargetWire.Write(new ShotTarget
            {
                Caster = caster, Kind = kind, Index = index, Cast = cast, Round = round,
                Target = wizard != null ? (byte)wizard.playerID : ShotTarget.Enemy,
                EnemyId = wizard == null ? (ushort)enemy!.Id : (ushort)0, X = place.X, Y = place.Y, Way = place.Way
            }));
        }

        /// <summary>Host: this phantom found nobody at that pick, and ends.</summary>
        /// <param name="place">An orb: where it is, it bursts there.</param>
        internal static void TellNobody(byte caster, byte kind, byte index, byte round, ushort cast, ShotTarget place = default(ShotTarget)) =>
            NetManager.SendMsg(MsgType.ShotTarget, ShotTargetWire.Write(new ShotTarget
                { Caster = caster, Kind = kind, Index = index, Cast = cast, Round = round, Target = ShotTarget.Nobody, X = place.X, Y = place.Y, Way = place.Way }));

        internal static Entity? TargetOf(PhantomKnight knight) => KnightTarget(knight);

        /// <summary>Guest: this one goes for nobody any more.</summary>
        internal static void GoesForNobody(PhantomKnight knight)
        {
            if (Of(knight) is Shot shot) shot.Told = null;
            KnightTarget(knight) = null;
        }

        /// <summary>Guest: whom the host's goes for, as far as it has said so.</summary>
        internal static Entity? HostsTargetOf(PhantomKnight knight) => Of(knight)?.Told is Entity told && told != null ? told : KnightTarget(knight);

        /// <summary>Host: a run of this knight has ended here, seen from its target, and which way it runs on.</summary>
        internal static void TellRunEnd(PhantomKnight knight, byte strikesLeft, ushort place, byte way)
        {
            var shot = Of(knight);
            if (shot == null) return;
            NetManager.SendMsg(MsgType.ShotTarget, ShotTargetWire.Write(new ShotTarget
                { Caster = shot.Caster, Kind = ShotTarget.KnightRun, Index = shot.Index, Cast = shot.Cast, Round = strikesLeft, Target = way, EnemyId = place }));
        }

        /// <summary>For the recorder, the same on every screen: its wizard, the cast and which of its knights.</summary>
        internal static string NameOf(PhantomKnight knight) => Of(knight) is Shot shot ? $"w{shot.Caster}.{shot.Cast}.{shot.Index}" : "-";

        /// <summary>Host: this knight is gone before its last strike.</summary>
        internal static void TellOver(PhantomKnight knight, byte progress)
        {
            var shot = Of(knight);
            if (shot != null) NetManager.SendMsg(MsgType.ShotTarget, ShotTargetWire.Write(new ShotTarget { Caster = shot.Caster, Kind = ShotTarget.KnightOver, Index = shot.Index, Cast = shot.Cast, Round = progress,
                Target = KnightTarget(knight) == null ? ShotTarget.Nobody : shot.Caster }));
        }

        /// <summary>Host: this knight strikes to that side and runs on that way (SharedRun.Way).</summary>
        internal static void TellSide(PhantomKnight knight, byte strikesLeft, byte side, byte way)
        {
            var shot = Of(knight);
            if (shot != null) NetManager.SendMsg(MsgType.ShotTarget, ShotTargetWire.Write(new ShotTarget { Caster = shot.Caster, Kind = ShotTarget.KnightSide, Index = shot.Index, Cast = shot.Cast, Round = strikesLeft, Target = side, EnemyId = way }));
        }

        private static void Show(ShotTarget word)
        {
            var shot = _shots.FindLast(s => s.Kind == word.Kind && word.IsAbout(s.Caster, s.Cast, s.Index) && s.It != null);
            if (shot == null)
            {
                _early.AddForgettingOldest(word, Time.time);
                return;
            }
            if (word.Target == ShotTarget.Nobody)
            {
                if (!(shot.It is HomingMissile none)) return;
                shot.FoundNone = true;
                shot.Told = null;
                if (!HasStruck(none)) MissileTarget(none) = null; // it flies straight on, as the host's does
                return;
            }
            // A missile that sets off a little later than the host's, for one that has just fallen: it sets off that way too, and flies on as the host's (MissilesPast).
            // A knight too. In every frame the deaths come before these words (PluginPump: 620, 650), so a word and a death that one long frame brought together found nobody:
            // the knight went for another enemy, 4 units from the host's, and showed a hit there that never was (shots-apart 2026-12-30_11-03-19, 135.6 s). KnightRuns keeps the body.
            var target = shot.It is HomingMissile || shot.It is PhantomKnight ? TargetOrFallen(word) : TargetOf(word);
            if (target == null || shot.It is HomingMissile && target.hurtBoxTransform == null) return;
            shot.Told = target;
            shot.ToldFor = word.Round;
            if (shot.It is PhantomKnight knight)
            {
                // The host's knight looks for another target whenever its own is gone, also when it has just struck, and also after its
                // last strike. One here that had struck as often struck once more then, in the air (spells-chaos of 2026-12-27, 81.1 s).
                int toCome = KnightRuns.ToCome(knight);
                if (KnightTarget(knight) == target || KnightTarget(knight) != null && SharedRun.ChoosesLater(toCome, word.Round)) return;
                KnightTarget(knight) = target;
                if (SharedRun.StrikesAgain(toCome, word.Round)) Arrived(knight) = false; // it stood at the wrong one already
            }
            else if (shot.It is HomingMissile missile && !HasStruck(missile))
            {
                if (Homes(missile))
                {
                    if (MissileTarget(missile)?.entity != target) MissileTarget(missile) = Entity.GetTargetInfoFromObject(target.gameObject, 0f);
                }
                else
                {
                    var way = Entity.GetTargetInfoFromObject(target.gameObject, 0f);
                    if (way == null || way.hurtBoxTransform == null) return; // fallen, and gone by now
                    Orbits(missile) = false;
                    // The game switches this on right before it, when the missile's own clock is up. One that the word called sooner sat on its knight and
                    // touched nobody, and burst where the knight was half a second later (moments-random 2026-12-29_03-12-18, 118.4 s: all ten of a cloud).
                    missile.attackBox.collider.enabled = true;
                    MissileTarget(missile) = way;
                    StartHoming.Invoke(missile, null);
                }
            }
        }

        /// <summary>Also one that has died since: for what leaps or shoots at a place once, and does not look again.</summary>
        internal static Entity? TargetOrFallen(ShotTarget word) => word.Target == ShotTarget.Enemy ? EnemyStateSync.EntityOrFallen(word.EnemyId) : TargetOf(word);

        internal static Entity? TargetOf(ShotTarget word)
        {
            if (word.Target == ShotTarget.Enemy) return EnemyStateSync.EntityOf(word.EnemyId);
            var wizards = GameController.playerScripts;
            return wizards != null && word.Target < wizards.Length ? wizards[word.Target] : null;
        }
    }
}
