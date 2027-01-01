using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Phantom lancers, archers and orbs pick one of the targets in reach, again for every jump, volley or dash.
    // Both screens pick by the same dice (AttackDice), so they differ only where one screen has a target in reach and
    // the other does not. The host says whom each of its picks was. A guest's own ones go by their own pick and turn
    // when the host's word is another. The damage is the host's in any case.
    // An archer whose target is more than 8.9 units away dashes nearer before it shoots. An enemy was at 9.0 on the host and at 8.7 on the
    // guest, so the host's dashed and the guest's shot at once, from 2.3 units beside (spells-chaos 2026-12-28_06-33-36, 168.5 s). So the
    // host says that with its pick, and a guest's that is about to pick waits for the word where the screens could differ (ArcherRange).
    // One that finds nobody ends. The last enemy died 46 ms later on a guest than on the host, and in between the guest's lancer picked
    // it and jumped once more (spells-chaos 2026-12-28_16-41-37, 82.9 s). So the host says "nobody" too, and the guest's ends or goes on.
    // An orb dashes through its target and stops behind it, three times, and each dash begins where the last one stopped. Close to the target a step aside is
    // another way altogether, so a little became 4.2 units after two dashes, and it bursts and strikes there (spells-chaos 2026-12-28_23-11-29, 190.5 s). So
    // the word about an orb also says from where and which way it goes, and a guest's goes on from there.
    // A lancer jumps to where its target stands as it picks, and an archer shoots from where it stands. After a blow or a push the target is elsewhere here as the pick is made,
    // and a wizard in motion had its archers beside the host's. So the word about these also says the place: a guest's lancer comes down there, and its archer slides there.
    // An orb that finds nobody bursts in that same moment. A guest's own is ahead of the word, so where the host's had somebody at the edge of its reach it was gone
    // while the host's dashed on for 2 s (shots-apart 2026-12-29_00-09-56). Now it stays until the word is here and dashes on or bursts then. An archer's wait was too short for
    // that: a slow picture of the host's makes the word later than a round trip (SharedRun.OrbStays).
    // The word of an orb that found nobody says the place too: it bursts at once, and a guest's own that was elsewhere burst there (shots-apart 2026-12-29_18-32-16, where the test
    // had put it 2 units aside). In play it is up to 0.4 units off, as an orb glides on after its dash.
    // A lancer's jump ends at whatever stands in its way (ThrownItem.InitThrow). Something stood there on the host only, and the word named the place behind it: both guests' came down
    // 2.8 units further on (playthrough-earth 2026-12-30_17-08-13, 367.4 s). So the word names where the jump ends, and a guest's looks no more whether the way is free here.
    [ModFeature]
    internal static class PhantomTargetSync
    {
        private const float WordSec = 2f; // the host's word for a pick that this screen has not made yet waits this long
        private const int OrbsOfOne = 4;  // numbers kept for the orbs of one summoner, which makes three

        private sealed class Phantom
        {
            public Component It = null!;
            public byte Caster, Kind, Index;
            public ushort Cast;
            public byte Picks; // how often it has looked for a target
            public float AsksSince = -1f; // guest: an archer waits for the host's word about its next pick
            public Vector2 From;   // an orb, an archer: where it made its last pick
            public readonly SetDownShift Shift = new SetDownShift(); // guest: an archer on its way to where the host's stands
            public bool FoundNone; // guest: it ended because it found nobody here
            public byte WaitsFor;  // guest: the pick at which an orb found nobody and stays for the host's word, 0 = none yet
            public float WaitsSince;
            public bool Last;      // an orb: this is its last dash
        }

        private static readonly List<Phantom> _all = new List<Phantom>(); // oldest first
        private static readonly EarlyNews<ShotTarget> _early = new EarlyNews<ShotTarget>(WordSec, 64);
        private static readonly List<KeyValuePair<PhantomSummoner, Phantom>> _summoners = new List<KeyValuePair<PhantomSummoner, Phantom>>(); // what its first orb will be
        private static readonly int[] _lancers = new int[NetManager.MaxSlots], _archers = new int[NetManager.MaxSlots], _summoned = new int[NetManager.MaxSlots];
        private static int _lancersOf = -1; // the slot whose cast makes lancers right now
        private static ushort _lancersCast;

        private static readonly AccessTools.FieldRef<Player.UsePhantomArchers, PhantomArcher> Archer =
            AccessTools.FieldRefAccess<Player.UsePhantomArchers, PhantomArcher>("currentPA");
        private static readonly AccessTools.FieldRef<Player.UsePhantomSummoners, PhantomSummoner> Summoner =
            AccessTools.FieldRefAccess<Player.UsePhantomSummoners, PhantomSummoner>("curSum");
        private static readonly AccessTools.FieldRef<PhantomSummoner, PhantomOrb> NewOrb = AccessTools.FieldRefAccess<PhantomSummoner, PhantomOrb>("currentPO");
        private static readonly AccessTools.FieldRef<PhantomSummoner, List<PhantomOrb>> Orbs = AccessTools.FieldRefAccess<PhantomSummoner, List<PhantomOrb>>("orbList");

        private static readonly AccessTools.FieldRef<PhantomLancer, TargetInfo?> LancerTarget = AccessTools.FieldRefAccess<PhantomLancer, TargetInfo?>("targetInfo");
        private static readonly AccessTools.FieldRef<PhantomLancer, Vector2> LancerGoal = AccessTools.FieldRefAccess<PhantomLancer, Vector2>("targetPosition");
        private static readonly AccessTools.FieldRef<PhantomLancer, bool> Jumps = AccessTools.FieldRefAccess<PhantomLancer, bool>("jumpStarted");
        private static readonly AccessTools.FieldRef<PhantomLancer, ThrownItem> Throw = AccessTools.FieldRefAccess<PhantomLancer, ThrownItem>("throwScript");
        private static readonly AccessTools.FieldRef<ThrownItem, bool> StopsShort = AccessTools.FieldRefAccess<ThrownItem, bool>("useLineCastPosition");
        private static readonly AccessTools.FieldRef<ThrownItem, Vector2> ThrowGoal = AccessTools.FieldRefAccess<ThrownItem, Vector2>("targetPosition");
        private static readonly AccessTools.FieldRef<PhantomArcher, TargetInfo?> ArcherTarget = AccessTools.FieldRefAccess<PhantomArcher, TargetInfo?>("targetInfo");
        private static readonly AccessTools.FieldRef<PhantomArcher, bool> Opens = AccessTools.FieldRefAccess<PhantomArcher, bool>("isFirstAtk");
        private static readonly AccessTools.FieldRef<PhantomArcher, bool> Leaves = AccessTools.FieldRefAccess<PhantomArcher, bool>("resetQueued");
        private static readonly AccessTools.FieldRef<PhantomArcher, bool> Stands = AccessTools.FieldRefAccess<PhantomArcher, bool>("dashCompleted");
        private static readonly AccessTools.FieldRef<PhantomArcher, bool> Shoots = AccessTools.FieldRefAccess<PhantomArcher, bool>("atkStarted");
        private static readonly AccessTools.FieldRef<PhantomArcher, int> Pause = AccessTools.FieldRefAccess<PhantomArcher, int>("delayStopwatchID");
        private static readonly AccessTools.FieldRef<PhantomOrb, TargetInfo?> OrbTarget = AccessTools.FieldRefAccess<PhantomOrb, TargetInfo?>("targetInfo");
        private static readonly AccessTools.FieldRef<PhantomOrb, Vector2> OrbWay = AccessTools.FieldRefAccess<PhantomOrb, Vector2>("atkVector");
        private static readonly AccessTools.FieldRef<PhantomOrb, float> OrbAngle = AccessTools.FieldRefAccess<PhantomOrb, float>("targetAngle");
        private static readonly AccessTools.FieldRef<PhantomLancer, bool> LancerLeaves = AccessTools.FieldRefAccess<PhantomLancer, bool>("resetQueued");
        private static readonly AccessTools.FieldRef<PhantomLancer, bool> Jumped = AccessTools.FieldRefAccess<PhantomLancer, bool>("jumpCompleted");
        private static readonly AccessTools.FieldRef<PhantomLancer, Vector2> JumpedFrom = AccessTools.FieldRefAccess<PhantomLancer, Vector2>("currentPosition");
        private static readonly System.Reflection.MethodInfo LancerEnds = AccessTools.DeclaredMethod(typeof(PhantomLancer), "EndAttack");
        private static readonly System.Reflection.MethodInfo ArcherEnds = AccessTools.DeclaredMethod(typeof(PhantomArcher), "EndAttack");
        private static readonly System.Reflection.MethodInfo OrbEnds = AccessTools.DeclaredMethod(typeof(PhantomOrb), "DestroyOrb");
        private static readonly AccessTools.FieldRef<Entity, Movement> Moves = AccessTools.FieldRefAccess<Entity, Movement>("movement");
        private static readonly AccessTools.FieldRef<Entity, Attack> Strikes = AccessTools.FieldRefAccess<Entity, Attack>("attack");

        private static IEnumerable<Action> PatchParts(Harmony h)
        {
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(PhantomTargetSync), name);
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(Player.UsePhantomLancers), "ExecuteSkill"), prefix: Own(nameof(LancersBegin)), finalizer: Own(nameof(LancersMade)));
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(PhantomLancer), "Awake"), postfix: Own(nameof(Lancer)));
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(Player.UsePhantomArchers), "ExecuteSkill"), prefix: Own(nameof(ArchersBegin)));
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(Player.UsePhantomArchers), "CreateArcher"), postfix: Own(nameof(ArcherMade)));
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(Player.UsePhantomSummoners), "ExecuteSkill"), prefix: Own(nameof(SummonersBegin)));
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(Player.UsePhantomSummoners), "CreateSummoner"), postfix: Own(nameof(SummonerMade)));
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(PhantomSummoner), "CreateOrb"), postfix: Own(nameof(OrbMade)));
            foreach (var type in new[] { typeof(PhantomLancer), typeof(PhantomArcher), typeof(PhantomOrb) })
                yield return () => h.Patch(AccessTools.DeclaredMethod(type, "FindTarget"), postfix: Own(nameof(Picked)));
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(PhantomArcher), "Update"), prefix: Own(nameof(ArcherGoesOn)));
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(PhantomOrb), "Attack"), prefix: Own(nameof(OrbLooks)));
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(PhantomOrb), "DestroyOrb"), prefix: Own(nameof(OrbMayBurst)));
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(PhantomOrb), "Update"), postfix: Own(nameof(OrbWaited)));
        }

        private static void OnSessionEnd()
        {
            _all.Clear();
            _early.Clear();
            _summoners.Clear();
            _lancersOf = -1;
        }

        // The wizard, or what it made, went with its floor, and nobody asks for it again. Named here it would stay in memory with all that hangs on it.
        private static void ForgetGone()
        {
            _all.RemoveAll(p => p.It == null);
            _summoners.RemoveAll(s => s.Key == null);
        }

        private static bool Wizard(int slot) => slot >= 0 && slot < NetManager.MaxSlots;

        private static void LancersBegin(Player.UsePhantomLancers __instance)
        {
            _lancersOf = __instance.parent.playerID;
            _lancersCast = AttackDice.CastNumber(__instance);
            if (Wizard(_lancersOf)) _lancers[_lancersOf] = 0;
        }

        private static void LancersMade() => _lancersOf = -1;

        private static void Lancer(PhantomLancer __instance)
        {
            if (Wizard(_lancersOf)) Add(__instance, ShotTarget.Lancer, _lancersOf, _lancersCast, _lancers[_lancersOf]++);
        }

        private static void ArchersBegin(Player.UsePhantomArchers __instance)
        {
            if (Wizard(__instance.parent.playerID)) _archers[__instance.parent.playerID] = 0;
        }

        private static void ArcherMade(Player.UsePhantomArchers __instance)
        {
            int caster = __instance.parent.playerID;
            if (Wizard(caster)) Add(Archer(__instance), ShotTarget.Archer, caster, AttackDice.CastNumber(__instance), _archers[caster]++);
        }

        private static void SummonersBegin(Player.UsePhantomSummoners __instance)
        {
            if (Wizard(__instance.parent.playerID)) _summoned[__instance.parent.playerID] = 0;
        }

        // Which summoner makes its orbs first is up to its own dice and frames: they are numbered by summoner.
        private static void SummonerMade(Player.UsePhantomSummoners __instance)
        {
            int caster = __instance.parent.playerID;
            if (!Wizard(caster)) return;
            _summoners.RemoveAll(s => s.Key == null);
            _summoners.Add(new KeyValuePair<PhantomSummoner, Phantom>(Summoner(__instance),
                new Phantom { Caster = (byte)caster, Cast = AttackDice.CastNumber(__instance), Index = WireFit.Byte("orbs of phantom summoners", _summoned[caster]++ * OrbsOfOne) }));
        }

        private static void OrbMade(PhantomSummoner __instance)
        {
            int summoner = _summoners.FindIndex(s => ReferenceEquals(s.Key, __instance));
            if (summoner < 0) return;
            var first = _summoners[summoner].Value;
            Add(NewOrb(__instance), ShotTarget.Orb, first.Caster, first.Cast, first.Index + Orbs(__instance).Count - 1);
        }

        private static void Add(Component it, byte kind, int caster, ushort cast, int index)
        {
            _all.RemoveAll(p => p.It == null || ReferenceEquals(p.It, it));
            if (NetManager.SessionActive) _all.Add(new Phantom { It = it, Caster = (byte)caster, Cast = cast, Kind = kind, Index = (byte)index });
        }

        private static TargetInfo? InfoOf(Component it) =>
            it is PhantomLancer lancer ? LancerTarget(lancer) : it is PhantomArcher archer ? ArcherTarget(archer) : OrbTarget((PhantomOrb)it);

        private static void Picked(Component __instance, ref bool __result)
        {
            var phantom = _all.Find(p => ReferenceEquals(p.It, __instance));
            if (phantom == null) return;
            phantom.Picks++;
            if (!(__instance is PhantomLancer)) phantom.From = __instance.transform.position;
            if (NetManager.IsHost)
            {
                var chosen = __result ? InfoOf(__instance)?.entity : null;
                if (!__result) ShotTargetSync.TellNobody(phantom.Caster, phantom.Kind, phantom.Index, phantom.Picks, phantom.Cast, __instance is PhantomOrb ? PlaceOf(__instance) : default(ShotTarget));
                if (chosen == null) return;
                byte round = __instance is PhantomArcher its ? ShotTargetWire.ArcherRound(phantom.Picks, !Opens(its) && IsFar(its)) : phantom.Picks;
                ShotTargetSync.Tell(phantom.Caster, phantom.Kind, phantom.Index, round, chosen, phantom.Cast, PlaceOf(__instance));
                return;
            }
            phantom.AsksSince = -1f;
            phantom.FoundNone = !__result;
            if (__instance is PhantomLancer jumper) StopsShort(Throw(jumper)) = true; // unless the host's word is here
            if (!_early.TryTake(Time.time, word => Answers(word, phantom, phantom.Picks), out var told)) return;
            if (told.Target == ShotTarget.Nobody)
            {
                __result = false; // the game ends it
                EndsAt(phantom.It, told);
                phantom.FoundNone = false;
                return;
            }
            var target = ShotTargetSync.TargetOrFallen(told);
            if (target == null) return;
            Follow(phantom, target, told);
            var info = InfoOf(phantom.It);
            if (info == null || info.entity != target) return;
            __result = true; // also one that found nobody here
            phantom.FoundNone = false;
            var archer = __instance as PhantomArcher;
            if (archer == null) return;
            // The game asks this place only for that, and for the way of the dash.
            Vector3 way = info.position - archer.transform.position;
            info.position = archer.transform.position + way * ArcherRange.Stretch(way.x, way.y, ShotTargetWire.DashesNearer(told));
        }

        private static bool Answers(ShotTarget word, Phantom phantom, int pick) => Means(word, phantom)
            && (word.Target == ShotTarget.Nobody ? ShotTargetWire.EndsNow(pick, word) : ShotTargetWire.Pick(word) == pick);

        private static bool IsFar(PhantomArcher archer)
        {
            Vector2 way = ArcherTarget(archer)!.position - archer.transform.position;
            return ArcherRange.IsFar(way.x, way.y);
        }

        // Guest. False: it is about to pick, and the host's word could be another than what is seen here.
        private static bool ArcherGoesOn(PhantomArcher __instance)
        {
            Slide(__instance);
            if (_all.Count == 0 || !NetManager.SessionActive || NetManager.IsHost || Opens(__instance) || Shoots(__instance)
                || Leaves(__instance) || !Stands(__instance) || !ChaosStopwatch.Check(Pause(__instance))) return true;
            var phantom = _all.Find(p => ReferenceEquals(p.It, __instance));
            if (phantom == null || _early.Has(word => Answers(word, phantom, phantom.Picks + 1))) return true;
            return ArcherRange.GoesOn(ref phantom.AsksSince, IsInDoubt(__instance), Time.time, HostsWord.WhileSilent);
        }

        private static void OrbLooks(PhantomOrb __instance, bool __0)
        {
            var phantom = _all.Find(p => ReferenceEquals(p.It, __instance));
            if (phantom != null) phantom.Last = __0;
        }

        // Guest. False: it has just found nobody here, and the host's word about this pick is not here yet. Once for each pick.
        private static bool OrbMayBurst(PhantomOrb __instance)
        {
            if (!NetManager.SessionActive || NetManager.IsHost) return true;
            var phantom = _all.Find(p => ReferenceEquals(p.It, __instance));
            if (phantom == null || !phantom.FoundNone || phantom.WaitsFor == phantom.Picks) return true;
            phantom.WaitsFor = phantom.Picks;
            phantom.WaitsSince = Time.time;
            return false;
        }

        private static void OrbWaited(PhantomOrb __instance)
        {
            if (_all.Count == 0) return;
            var phantom = _all.Find(p => ReferenceEquals(p.It, __instance));
            if (phantom == null || !phantom.FoundNone || phantom.WaitsFor != phantom.Picks || NetManager.SessionActive
                && SharedRun.OrbStays(HostsWord.Waited(phantom.WaitsSince))) return;
            phantom.FoundNone = false;
            OrbEnds.Invoke(__instance, null);
        }

        private static bool IsInDoubt(PhantomArcher archer) =>
            IsAnyInDoubt(archer, GameController.enemies) || GameController.pvpOn && IsAnyInDoubt(archer, GameController.allies);

        private static bool IsAnyInDoubt(PhantomArcher archer, List<GameObject> all)
        {
            Vector2 at = archer.transform.position;
            foreach (var one in all)
                if (one != null && (archer.parentEnt == null || one != archer.parentEnt.gameObject)
                    && ArcherRange.IsInDoubt(Vector2.Distance(at, one.transform.position))) return true;
            return false;
        }

        private static bool Means(ShotTarget word, Phantom phantom) =>
            word.Kind == phantom.Kind && word.IsAbout(phantom.Caster, phantom.Cast, phantom.Index);

        internal static void Show(ShotTarget word)
        {
            var phantom = _all.FindLast(p => Means(word, p) && p.It != null);
            int due = phantom == null ? 1 : ShotTargetWire.Due(phantom.Picks, ShotTargetWire.Pick(word));
            bool nobody = word.Target == ShotTarget.Nobody;
            if (nobody && phantom != null && ShotTargetWire.EndsNow(phantom.Picks, word))
            {
                EndsAt(phantom.It, word);
                End(phantom);
                return;
            }
            if (due < 0) return; // it has gone on to its next one
            if (due > 0)
            {
                _early.AddForgettingOldest(word, Time.time);
                return;
            }
            var target = ShotTargetSync.TargetOrFallen(word);
            if (target == null) return;
            if (phantom!.FoundNone) GoOn(phantom, word);
            else Follow(phantom, target, word);
        }

        // Guest: an orb bursts where the host's found nobody.
        private static void EndsAt(Component it, ShotTarget word)
        {
            if (!(it is PhantomOrb orb)) return;
            orb.transform.position = new Vector3(word.X, word.Y, orb.transform.position.z);
            if (orb.rigidbody2D != null) orb.rigidbody2D.position = new Vector2(word.X, word.Y);
        }

        // Guest, whose phantom is ahead of the host's: the host's found nobody, this one has somebody and is on its way.
        private static void End(Phantom phantom)
        {
            if (phantom.It is PhantomLancer lancer)
            {
                if (LancerLeaves(lancer)) return;
                if (Jumps(lancer) && !Jumped(lancer))
                {
                    Throw(lancer).enabled = false; // or it lands and strikes
                    lancer.transform.position = JumpedFrom(lancer);
                }
                LancerEnds.Invoke(lancer, null);
            }
            else if (phantom.It is PhantomArcher archer)
            {
                if (!Leaves(archer)) ArcherEnds.Invoke(archer, null);
            }
            else OrbEnds.Invoke(phantom.It, null);
        }

        // Guest: it found nobody here and is leaving, and the host's found somebody. It picks once more. An orb has waited for that (OrbMayBurst).
        private static void GoOn(Phantom phantom, ShotTarget word)
        {
            if (phantom.It is PhantomLancer lancer)
            {
                LancerLeaves(lancer) = false;
                Jumps(lancer) = false;
            }
            else if (phantom.It is PhantomArcher archer)
            {
                Leaves(archer) = false;
                Shoots(archer) = false;
            }
            phantom.FoundNone = false;
            phantom.Picks--;
            _early.AddForgettingOldest(word, Time.time);
            if (phantom.It is PhantomOrb orb) orb.Attack(phantom.Last); // the others look again by themselves
        }

        // Host: it jumps in this very frame, from here.
        private static Vector2 JumpEnds(PhantomLancer lancer)
        {
            var thrown = Throw(lancer);
            return StopsShort(thrown) ? thrown.GetLineCastTargetPosition(lancer.transform.position, LancerGoal(lancer)) : LancerGoal(lancer);
        }

        private static ShotTarget PlaceOf(Component phantom)
        {
            Vector2 at = phantom is PhantomLancer lancer ? JumpEnds(lancer) : (Vector2)phantom.transform.position;
            if (!(phantom is PhantomOrb orb)) return new ShotTarget { X = at.x, Y = at.y };
            var way = OrbWay(orb);
            return new ShotTarget { X = at.x, Y = at.y, Way = SharedRun.Way(way.x, way.y) };
        }

        // Guest: it goes for whom the host's goes for, an orb also from the same place and the same way, a lancer to the same place, an archer from the same.
        private static void Follow(Phantom phantom, Entity target, ShotTarget word)
        {
            var orb = phantom.It as PhantomOrb;
            Vector2 way = orb != null ? OrbWay(orb) : Vector2.zero;
            Turn(phantom.It, target);
            if (phantom.It is PhantomLancer lancer)
            {
                LancerGoal(lancer) = new Vector2(word.X, word.Y);
                StopsShort(Throw(lancer)) = false; // what stands in the way here does not on the host
                if (Jumps(lancer)) JumpBends(lancer);
            }
            else if (phantom.It is PhantomArcher archer) StandAt(phantom, archer, new Vector2(word.X, word.Y));
            if (orb == null || OrbTarget(orb)?.entity != target) return;
            if (way == Vector2.zero) way = OrbWay(orb); // it had found nobody here
            Vector2 at = orb.transform.position;
            ShotTargetWire.Follow(word, phantom.From.x, phantom.From.y, ref at.x, ref at.y, ref way.x, ref way.y);
            phantom.From = new Vector2(word.X, word.Y);
            orb.transform.position = new Vector3(at.x, at.y, orb.transform.position.z);
            if (orb.rigidbody2D != null) orb.rigidbody2D.position = at;
            Go(orb, way);
        }

        // It can have dashed on since its pick, so it goes by the difference. At once if a wall is between: the host's stands beyond it.
        private static void StandAt(Phantom phantom, PhantomArcher archer, Vector2 there)
        {
            Vector2 way = there - phantom.From, at = archer.transform.position;
            phantom.Shift.Begin(way.x, way.y, Physics2D.Linecast(at, at + way, ChaosCollisions.layerAllWallAndObst).collider != null);
        }

        private static void Slide(PhantomArcher archer)
        {
            if (!NetManager.SessionActive || NetManager.IsHost) return;
            var phantom = _all.Find(p => ReferenceEquals(p.It, archer));
            if (phantom == null || !phantom.Shift.Goes) return;
            phantom.Shift.Step(Time.deltaTime, out float x, out float y);
            BodyMoves.By(archer.transform, archer.rigidbody2D, new Vector2(x, y));
        }

        // The jump under way goes to its new goal.
        private static void JumpBends(PhantomLancer lancer)
        {
            ThrowGoal(Throw(lancer)) = LancerGoal(lancer);
            AxeLanding.CountsToTheEnd(Throw(lancer));
        }

        private static void Turn(Component it, Entity target)
        {
            var old = InfoOf(it);
            if (old != null && old.entity == target) return;
            var info = Entity.GetTargetInfoFromObject(target.gameObject, Vector2.Distance(it.transform.position, target.transform.position));
            if (info == null) return;
            if (it is PhantomLancer lancer)
            {
                // It aims a little beside its target, by the same dice on every screen.
                Vector2 beside = old != null ? LancerGoal(lancer) - (Vector2)old.position : Vector2.zero;
                LancerTarget(lancer) = info;
                LancerGoal(lancer) = (Vector2)info.position + beside;
                if (Jumps(lancer)) JumpBends(lancer);
            }
            else if (it is PhantomArcher archer) ArcherTarget(archer) = info; // it aims anew every frame
            else
            {
                var orb = (PhantomOrb)it;
                OrbTarget(orb) = info;
                Go(orb, ((Vector2)(info.position - orb.transform.position)).normalized);
            }
        }

        private static void Go(PhantomOrb orb, Vector2 way)
        {
            OrbWay(orb) = way;
            OrbAngle(orb) = Globals.GetRotationVector(way).z;
            var movement = Moves(orb);
            if (movement.moveVector != Vector2.zero) movement.moveVector = way;
            movement.dashVector = way;
            Strikes(orb).knockbackOverwriteVector = way;
        }
    }
}
