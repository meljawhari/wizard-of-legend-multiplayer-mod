#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // hit-count, with two guests
    // How many blows in a row hit a stunned boss is counted by the host, and all screens show its number (HitCountSync).
    //   count-dummy, -small, -FireBoss, -EarthBoss, -AirBoss, -IceBoss, -LightningBoss, -FinalBoss   the host lets all three wizards strike the
    //                practice dummy of the hub, a small boss and every boss, seven blows in 0.6 s: the line that counts along and the big text name the same numbers on every screen, and the
    //                text names all blows. The last boss stands behind his shield, and as in the game the blow that breaks it stuns him and is the first of the row. The guests strike their copies of the dummy five times meanwhile by their own word alone, which counts for nothing
    //   breaks-free  the fire boss loses 40 % of its health in a stun, and the next blow makes it break out: one burst on every screen, the guests' by the
    //                host's word. Then it loses them right after a blow, which the guests hear of together with it: no burst on any
    //   poses-SpellBookNpc-1, -2, poses-WardrobeNpc-, poses-MimicNpc-   what the spell book, the wardrobe and the relic chest of the own room do by
    //                themselves for 45 s: the same at the same moments on every screen (IdlePoses)
    //   anew-MimicNpc-1, -2   the guests' chests are what they are not, and begin as in a room that has just appeared: from then on they do as the host's
    //   missed-MimicNpc-1, -2   the guests' chests stand still at one moment and are then what they would not be, as in a room that appears just then: from
    //                then on they do as the host's
    //   greets-Wardrobe-0, -1, -2, greets-Book-   every screen hears in one frame that a friend spoke to it and that it opened: it greets, then opens
    //   anew-SpellBookNpc-1, -2   and the first guest's book begins to breathe anew, the second's 2 s later, as after a talk or for who has just come: after
    //                one pose that a book may miss, they strike the same again
    //   poses-FireBoss, -EarthBoss   the test sends the boss into its Idle six times: it strikes the same pose each time on every screen (AttackDice)
    //
    // Without the fix: in HitCountSync.cs, StruckPrefix, begin with "return;", and in Show too. Expected then: count-* fail, the guests show no
    // text.
    // Without the fix: in HitCountSync.cs, StunPrefix, leave out the line of IsGuest. Expected then: breaks-free fails, the guests burst more often.
    // Without the fix: in AttackDice.cs, without the lines of FireBossIdleState and EarthBossIdleState: poses-* fail, but for 1 in 100 runs or so.
    // Without the fix: in IdlePoses.cs, PosePrefix, begin with "__state = null; return true;" and ChestPrefix with "__state = null; return;".
    // Expected then: poses-SpellBookNpc-*, -WardrobeNpc-* and -MimicNpc-* fail.
    // Without the fix: in IdlePoses.cs, ChestPrefix, leave out the call of BeginAsTheOthers. Expected then: anew-MimicNpc-* fail in most runs.
    // Without the fix: in SharedMoments.cs, HasMissed always false. Expected then: missed-MimicNpc-* fail in most runs.
    // Without the fix: in GreetingFirst.cs, IsDue always false. Expected then: greets-* fail, no greeting.
    // Without the fix: in SharedMoments.cs, BookLeastMs = 2000 and BookMostMs = 5000. Expected then: one of anew-SpellBookNpc-* fails in every second run.
    [Scenario("hit-count")]
    internal sealed class HitCountProof : SweepSession, IAutoTestScenario
    {
        private const string Room = "room", Dummy = "dummy", Small = "small", Ready = "ready", Anew = "anew", Missed = "missed", Greets = "greets", None = "none";
        private const string DummyScene = "Hub", SmallScene = "IceBossLevel", SmallKind = "SuperKnight";
        private const float LimitSec = 20f, IntroSec = 30f, StunSec = 8f, ShownSec = 1f, BetweenSec = 0.1f, PoseSec = 1.2f, AwakeSec = 1f, LessHealth = 0.6f;
        private const int Blows = 7, GuestBlows = 5, Tries = 4, Poses = 6, LeastPoses = 4;
        private const float IdleSec = 45f, GreetOpenSec = 2f, GreetShutSec = 1f;
        private static readonly string[] MoveNames = { "Bounce", "Open", "Close", "BigChomp", "Straighten", "Unstraighten" };
        private readonly List<string> _moves = new List<string>(); // of the wardrobe or the book, as this screen drew them
        private float _greetsAt;
        private bool _greetFreed;
        private const int IdleApartMs = 300, IdleEdgeMs = 1500, LeastIdle = 4; // a slow screen strikes a pose some frames later
        private const int BookAgainMs = 8000; // from the order on: the later breath, and the longest time that a moment can still come after it
        private const float BookLaterSec = 2f;
        private static readonly Type[] Idlers = { typeof(SpellBookNpc), typeof(WardrobeNpc), typeof(MimicNpc) };
        private static readonly string[] IdleNames =
            { "BigChomp", "LeftRight", "Mustache", "Blink", "Peek", "Open", "Close", "LookLeft", "LookRight", "Opened" };

        private static readonly List<string> _line = new List<string>(), _text = new List<string>(); // what this screen showed
        private static readonly SortedDictionary<int, string> _poses = new SortedDictionary<int, string>(); // by the number of the state
        private readonly BoolVarStatMod _survive = new BoolVarStatMod("HitCount", true, 0);
        private readonly List<string> _idle = new List<string>(); // "kind=pose@time by the host's clock", as this screen showed them
        private readonly Dictionary<Type, float> _idleTime = new Dictionary<Type, float>();
        private readonly Dictionary<Type, int> _idlePose = new Dictionary<Type, int>();
        private static readonly AccessTools.FieldRef<MimicNpc, bool> ChestShut = AccessTools.FieldRefAccess<MimicNpc, bool>("closed");
        private static int _bursts;
        private int _left;       // guest: blows on its own dummy
        private float _nextBlow;

        public HitCountProof(IScenarioHost test) : base(test, false)
        {
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(HitCountProof), name) { priority = Priority.Last };
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(GameUI), "BroadcastNoticeMessage"), postfix: Own(nameof(LineShown)));
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(StageTitleUI), "AnnounceCombo"), postfix: Own(nameof(TextShown)));
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(OverdriveEffects), "Burst"), postfix: Own(nameof(BurstShown)));
            foreach (var state in new[] { typeof(FireBoss.FireBossIdleState), typeof(EarthBoss.EarthBossIdleState) })
                F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(state, "PlayAnimation"), postfix: Own(nameof(PoseShown)));
        }

        protected override string? CannotRun => Guests == 2 ? null : "this test needs exactly two guests";

        // -- What a screen shows -----------------------------------------------------------------

        private static void LineShown(string __0)
        {
            string says = TextManager.GetUIText("bossRoom-comboCounter");
            if (__0 != null && says.Length > 0 && __0.EndsWith(says, StringComparison.Ordinal)) _line.Add(__0.Substring(0, __0.Length - says.Length).Trim());
        }

        private static void BurstShown(int __0)
        {
            if (__0 == HitCountSync.BurstParticles) _bursts++;
        }

        private static void TextShown(int __0) => _text.Add(__0.ToString());

        // The first of each Idle: how many follow depends on the frame in which it ends.
        private static void PoseShown(object __instance, string ___currentAnimName)
        {
            if (AccessTools.Field(__instance.GetType(), "fsm").GetValue(__instance) is FSM fsm && EnemyStateSync.StateNumber(fsm, out _, out byte seq)
                && !_poses.ContainsKey(seq)) _poses[seq] = ___currentAnimName;
        }

        private static string Shown => $"line {(_line.Count == 0 ? None : string.Join(" ", _line.ToArray()))}, text {(_text.Count == 0 ? None : string.Join(" ", _text.ToArray()))}";
        private static string Posed => _poses.Count == 0 ? None : string.Join(" ", _poses.Select(p => $"{p.Key}={p.Value}").ToArray());

        private static void Forget()
        {
            _line.Clear();
            _text.Clear();
            _poses.Clear();
            _bursts = 0;
        }

        private static Entity? Target(string kind) =>
            kind == Dummy ? BossDummyHere()
            : kind == Small ? LivingEnemies().FirstOrDefault(e => e is MiniBoss)
            : AttackMeetsProof.FightingBoss();

        // Parts of the hub are only there once a player has won. The test wants the dummy in any case.
        private static BossDummy? _dummy; // found once: this is asked in every frame, and a look at all that is loaded took half of its time
        internal static BossDummy? BossDummyHere()
        {
            if (_dummy != null && _dummy.gameObject.activeInHierarchy) return _dummy;
            foreach (var dummy in Resources.FindObjectsOfTypeAll<BossDummy>())
            {
                if (dummy.gameObject.scene.name != DummyScene) continue; // the prefab
                for (Transform? part = dummy.transform; part != null; part = part.parent)
                    if (!part.gameObject.activeSelf) part.gameObject.SetActive(true);
                return _dummy = dummy;
            }
            return null;
        }

        private static void Blow(Entity target, Player by) => target.health.TakeDamage(new AttackInfo
        {
            entity = by, skillCategory = by.skillCategory, skillID = "HitCount", damage = 1, canHitStun = true, hitStunDurationModifier = 1f,
            attackerPosition = by.transform.position,
        }, by);

        // -- The host's script -------------------------------------------------------------------

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            yield return Idle("poses");
            yield return Idle(Anew);
            yield return Idle(Missed);
            yield return Greet(Keeper.Wardrobe, "Bounce Open Close");
            yield return Greet(Keeper.Book, "BigChomp Straighten Unstraighten");

            yield return Load(DummyScene);
            yield return Wait(AwakeSec);
            yield return Count(Dummy);

            yield return Load(SmallScene);
            yield return Until("free", LimitSec, () => IsFree(Wizard(0)));
            var small = Enemy.Spawn(SmallKind, Wizard(0).transform.position + 3f * Vector3.right, Level.levelContainer, false, true, false, true, false);
            HarmlessEnemy.Make(small);
            yield return Wait(AwakeSec);
            yield return Count(Small);

            foreach (string boss in new[] { "FireBoss", "EarthBoss", "AirBoss", "IceBoss", "LightningBoss", "FinalBoss" })
            {
                yield return Load(boss + "Level");
                yield return Until("free", LimitSec, () => IsFree(Wizard(0)) && IsFree(Wizard(1)) && IsFree(Wizard(2)));
                var room = SceneThings.One<BossRoomEventHandler>();
                if (room == null) { Test.Fail("count-" + boss, "no boss room"); continue; }
                // Beside the middle: something round stands there. The game calls the guests' wizards in.
                HostPlaces.PutQuietly(Wizard(0), (Vector2)room.GetComponent<Collider2D>().bounds.center + 2f * Vector2.right);
                yield return Until("boss-fights", IntroSec, () => Target(boss) != null);
                yield return Count(boss);
                if (boss == "FireBoss") yield return BreaksFree(boss);
                if (boss == "FireBoss" || boss == "EarthBoss") yield return Pose(boss); // the others have one pose
            }
        }

        private IEnumerator Greet(Keeper keeper, string expected)
        {
            Order(Greets, keeper.ToString());
            yield return Wait(GreetOpenSec + GreetShutSec);
            yield return Within(LimitSec, () => BothSay(says => says != ""));
            string[] all = { Moves, GuestSays(1), GuestSays(2) };
            for (int slot = 0; slot < all.Length; slot++)
                Tell($"{Greets}-{keeper}-{slot}", all[slot].StartsWith(expected, StringComparison.Ordinal), $"it did '{all[slot]}', expected '{expected}'");
        }

        private string Moves => _moves.Count == 0 ? None : string.Join(" ", _moves.ToArray());

        private void ObeyGreets(string[] order, bool isNew, float now)
        {
            var keeper = (Keeper)Enum.Parse(typeof(Keeper), order[2]);
            var animator = (SceneThings.One(keeper == Keeper.Wardrobe ? typeof(WardrobeNpc) : typeof(SpellBookNpc)) as Npc)?.GetComponentInChildren<Animator>();
            if (animator == null) return;
            int friend = Test.IsHostRole ? 1 : 0;
            if (isNew)
            {
                _moves.Clear();
                _greetsAt = now;
                _greetFreed = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                RoomKeepers.HearAtOnce(friend, keeper);
                return;
            }
            var state = animator.GetCurrentAnimatorStateInfo(0);
            string? name = MoveNames.FirstOrDefault(n => Animator.StringToHash(n) == state.shortNameHash);
            if (name != null && (_moves.Count == 0 || _moves[_moves.Count - 1] != name)) _moves.Add(name);
            if (!_greetFreed && now - _greetsAt >= GreetOpenSec)
            {
                _greetFreed = true;
                RoomKeepers.HearFree(friend);
            }
            if (now - _greetsAt >= GreetOpenSec + GreetShutSec && !Test.IsHostRole) Answer(order, Moves);
        }

        // Only what happened while all were watching counts. The chest goes on from what it did last, which may differ at first: its last ones.
        private IEnumerator Idle(string how)
        {
            Order(how == "poses" ? "arm" : how, Room);
            _idle.Clear();
            yield return Until("guests-ready", LimitSec, () => BothSay(says => says == Ready));
            long from = HostMs + IdleEdgeMs;
            yield return Wait(IdleSec);
            long until = HostMs - IdleEdgeMs;
            Order("say-idle");
            yield return Within(LimitSec, () => BothSay(says => says != ""));
            foreach (var kind in how == Anew ? new[] { typeof(MimicNpc), typeof(SpellBookNpc) } : how == Missed ? new[] { typeof(MimicNpc) } : Idlers)
            {
                long since = kind == typeof(SpellBookNpc) ? from + BookAgainMs : from;
                var here = IdlePosesOf(kind, string.Join(" ", _idle.ToArray())).Where(p => p.Key > since && p.Key < until).ToList();
                if (kind == typeof(MimicNpc) && how == "poses") here = here.Skip(Math.Max(0, here.Count - LeastIdle)).ToList();
                for (int guest = 1; guest <= 2; guest++)
                {
                    var there = IdlePosesOf(kind, GuestSays(guest));
                    var alone = here.Where(p => !there.Any(o => o.Value == p.Value && Math.Abs(o.Key - p.Key) <= IdleApartMs)).ToList();
                    int more = here.Count == 0 ? 0 : there.Count(p => p.Key > here[0].Key + IdleApartMs && p.Key < until
                        && !here.Any(o => o.Value == p.Value && Math.Abs(o.Key - p.Key) <= IdleApartMs));
                    Tell($"{how}-{kind.Name}-{guest}", here.Count >= LeastIdle && alone.Count == 0 && more == 0,
                        $"{here.Count} on the host, {alone.Count} of them not on the guest, {more} only there; host: {Written(here)}; guest: {Written(there)}");
                }
            }
        }

        private static string Written(List<KeyValuePair<long, string>> poses) => string.Join(" ", poses.Select(p => $"{p.Value}@{p.Key}").ToArray());

        private static List<KeyValuePair<long, string>> IdlePosesOf(Type kind, string said) =>
            said.Split(' ').Where(one => one.StartsWith(kind.Name + "=", StringComparison.Ordinal)).Select(one => one.Substring(kind.Name.Length + 1).Split('@'))
                .Select(one => new KeyValuePair<long, string>(long.Parse(one[1]), one[0])).ToList();

        private static long HostMs => NetManager.LocalClockMs + NetManager.HostClockOffsetMs;

        // Every frame: read from the picture itself, whoever chose it.
        private void WatchIdle()
        {
            foreach (var kind in Idlers)
            {
                var animator = (SceneThings.One(kind) as Npc)?.GetComponentInChildren<Animator>();
                if (animator == null) continue;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate; // whether this wizard has it in sight or not
                var state = animator.GetCurrentAnimatorStateInfo(0);
                bool begins = !_idlePose.TryGetValue(kind, out int pose) || pose != state.shortNameHash || state.normalizedTime < _idleTime[kind];
                _idlePose[kind] = state.shortNameHash;
                _idleTime[kind] = state.normalizedTime;
                string? name = begins ? IdleNames.FirstOrDefault(n => Animator.StringToHash(n) == state.shortNameHash) : null;
                if (name != null) _idle.Add($"{kind.Name}={name}@{HostMs}");
            }
        }

        private bool BothSay(Predicate<string> right) => right(GuestSays(1)) && right(GuestSays(2));

        private IEnumerator Count(string kind)
        {
            string here = "", first = "", second = "", unhurt = "";
            // A boss that gets away between two blows ends the row: once more then.
            for (int i = 0; i < Tries && !_text.Contains(Blows.ToString()); i++)
            {
                Test.Moments.Forget();
                Order("arm", kind);
                yield return Until("guests-ready", LimitSec, () => Target(kind) != null && BothSay(says => says == Ready));
                Forget();
                Order("count", kind);
                yield return Wait(BetweenSec);
                var target = Target(kind)!;
                var last = target as FinalBoss;
                // His shield takes every blow until it breaks. One point is left of it for the first blow.
                if (last != null)
                {
                    yield return Until("shield", LimitSec, () => LastBossPuppet.HasBarrier(last) && last.health.CurrentShieldValue > 0);
                    last.health.shieldStat.CurrentValue = 1f; // the property plays a sound
                }
                else if (target is Boss) target.fsm.ChangeState("Idle", true); // he can be hurt from then on
                // A small one opens its armor at the end of an attack, and this one attacks nobody (HarmlessEnemy): no blow made it flinch, so none counted (2026-12-28_23-25-59).
                // Not quietly, as in play.
                else if (target is MiniBoss small) small.AllowHurtState(true, false, false);
                int flinched = 0;
                for (int blow = 0; blow < Blows; blow++)
                {
                    yield return Wait(BetweenSec);
                    if (target == null) break;
                    target.health.CurrentHealthValue = (int)target.health.healthStat.ModifiedValue;
                    Blow(target, Wizard(blow % 3));
                    if (target.fsm.currentStateName == "Hurt") flinched++;
                }
                unhurt = flinched > 0 || target == null ? "" : $"; none made it flinch: it was in {target.fsm.currentStateName}, armor {(target.health.IgnoreHurtState ? "on" : "off")}";
                yield return Within(StunSec, () => _text.Count > 0);
                yield return Wait(ShownSec);
                here = Shown;
                Order("say");
                yield return Within(LimitSec, () => BothSay(says => says != ""));
                first = GuestSays(1);
                second = GuestSays(2);
                if (_text.Count > 0 && (first != here || second != here)) break;
            }
            bool all = _text.Count == 1 && _text[0] == Blows.ToString();
            Forget();
            Tell("count-" + kind, all && first == here && second == here, $"{Blows} blows; host: {here}; first guest: {first}; second: {second}{unhurt}");
        }

        private IEnumerator BreaksFree(string kind)
        {
            var says = new List<string>();
            foreach (bool before in new[] { true, false })
            {
                Order("arm", kind);
                yield return Until("guests-ready", LimitSec, () => Target(kind) != null && BothSay(s => s == Ready));
                Forget();
                var boss = Target(kind)!;
                int full = (int)boss.health.healthStat.ModifiedValue, less = (int)(full * LessHealth);
                boss.health.CurrentHealthValue = full;
                boss.fsm.ChangeState("Idle", true);
                Blow(boss, Wizard(0));
                yield return Wait(BetweenSec);
                if (before) boss.health.CurrentHealthValue = less;
                Blow(boss, Wizard(0));
                boss.health.CurrentHealthValue = less;
                yield return Wait(ShownSec);
                int here = _bursts;
                boss.health.CurrentHealthValue = full;
                Order("say-bursts");
                yield return Within(LimitSec, () => BothSay(s => s != ""));
                says.Add($"{here} {GuestSays(1)} {GuestSays(2)}");
            }
            Tell("breaks-free", says[0] == "1 1 1" && says[1] == "0 0 0",
                $"bursts on the host and the two guests: {says[0]} with the health lost before the blow (one each), {says[1]} with it lost after (none)");
        }

        private IEnumerator Pose(string kind)
        {
            Order("arm", kind);
            yield return Until("guests-ready", LimitSec, () => Target(kind) != null && BothSay(says => says == Ready));
            Forget();
            Order("pose", kind);
            yield return Wait(BetweenSec);
            for (int i = 0; i < Poses; i++)
            {
                Target(kind)?.fsm.ChangeState("Idle", true);
                yield return Wait(PoseSec);
            }
            var here = new Dictionary<string, string>();
            foreach (var one in _poses) here[one.Key.ToString()] = one.Value;
            string posed = Posed;
            Order("say-poses");
            yield return Within(LimitSec, () => BothSay(says => says != ""));
            for (int guest = 1; guest <= 2; guest++)
            {
                int same = 0, other = 0;
                foreach (string one in GuestSays(guest).Split(' '))
                {
                    string[] pose = one.Split('=');
                    if (pose.Length != 2 || !here.TryGetValue(pose[0], out string its)) continue;
                    if (its == pose[1]) same++;
                    else other++;
                }
                Tell($"poses-{kind}-{guest}", same >= LeastPoses && other == 0, $"{same} the same, {other} others; host: {posed}; guest: {GuestSays(guest)}");
            }
        }

        // -- Every screen ------------------------------------------------------------------------

        protected override void Obey(string[] order, bool isNew, float now)
        {
            for (int slot = 0; slot <= 2; slot++)
                if (Wizard(slot) != null) KeepAlive(Wizard(slot).health, _survive, true);
            if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == ScenarioGates.HubScene) WatchIdle();
            if (order[1] == Greets)
            {
                ObeyGreets(order, isNew, now);
                return;
            }
            if (Test.IsHostRole) return;
            switch (order[1])
            {
                case Anew:
                    if (isNew)
                    {
                        _idle.Clear();
                        Diagnostics.SyncRecorder.StepApart("the chest and the book are at another point of their picture");
                        if (SceneThings.One<MimicNpc>() is MimicNpc chest) ChestShut(chest) = !ChestShut(chest);
                        IdlePoses.Forget();
                        _bookAt = now + (NetManager.OwnSlot - 1) * BookLaterSec;
                    }
                    if (now >= _bookAt)
                    {
                        _bookAt = float.MaxValue;
                        (SceneThings.One<SpellBookNpc>() as Npc)?.GetComponentInChildren<Animator>().Play("Idle", -1, 0f);
                    }
                    Answer(order, Ready);
                    break;
                case Missed:
                    if (!(SceneThings.One<MimicNpc>() is MimicNpc still)) break;
                    if (isNew)
                    {
                        _idle.Clear();
                        _momentSeen = false;
                        Diagnostics.SyncRecorder.StepApart("the chest misses its moment");
                        still.enabled = false;
                    }
                    if (still.enabled) break;
                    if (IdlePoses.ChestIsDue) _momentSeen = true;
                    else if (_momentSeen)
                    {
                        ChestShut(still) = !ChestShut(still);
                        still.enabled = true;
                        Answer(order, Ready);
                    }
                    break;
                case "arm":
                    if (isNew)
                    {
                        Forget();
                        _idle.Clear();
                    }
                    if (!LoadingScreen.loading && Own != null && (order[2] == Room || Target(order[2]) is Entity there && !(there is TrainingDummy dummy && TrainingDummies.IsOwn(dummy)))) Answer(order, Ready);
                    break;
                case "count":
                    if (isNew) _left = order[2] == Dummy ? GuestBlows : 0;
                    if (_left == 0 || now < _nextBlow) break;
                    _left--;
                    _nextBlow = now + BetweenSec;
                    if (Target(Dummy) is Entity own) Blow(own, Own);
                    break;
                case "say":
                    if (isNew) Answer(order, Shown);
                    break;
                case "say-idle":
                    if (isNew) Answer(order, _idle.Count == 0 ? None : string.Join(" ", _idle.ToArray()));
                    break;
                case "say-bursts":
                    if (isNew) Answer(order, _bursts.ToString());
                    break;
                case "say-poses":
                    if (isNew) Answer(order, Posed);
                    break;
            }
        }

        private float _bookAt = float.MaxValue;
        private bool _momentSeen; // guest: the chest stood still at one

        private readonly List<KeyValuePair<string, string>> _good = new List<KeyValuePair<string, string>>(), _bad = new List<KeyValuePair<string, string>>();

        private void Tell(string name, bool right, string detail) => (right ? _good : _bad).Add(new KeyValuePair<string, string>(name, detail));

        protected override void Judge(bool isHost)
        {
            if (!isHost) return; // the host asks the guests
            foreach (var one in _good) Test.Pass(one.Key, one.Value);
            foreach (var one in _bad) Test.Fail(one.Key, one.Value);
        }
    }
}
#endif
