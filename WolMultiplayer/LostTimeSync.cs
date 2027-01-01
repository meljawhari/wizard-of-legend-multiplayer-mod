using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The clocks that each screen counts itself, after a frame so long that the game did not count all of it (Network/LostTime.cs). A guest whose game stood still sets them
    // on by itself. The host tells the guests when its own did (ArcanaRest), and theirs wait for it. The host's clocks count. It changes its own only right at
    // their beginning: what begins late in a long frame gets the whole time, and the cooldown of a guest's arcana that begins right after one is over sooner.
    // While a level loads they are only summed up: a guest's clocks make up for the difference once the host has gone in (LoadClocks, ArriveTogether).
    // Not here: what the host tells all the time (health, meter, charges, places), and what belongs to a cast that goes on, which has syncs of its own.
    [ModFeature]
    internal static class LostTimeSync
    {
        private static readonly FieldInfo Shield = AccessTools.Field(typeof(Health), "invulnerabilityStopwatchID");
        private static readonly AccessTools.FieldRef<Dictionary<int, ChaosTimeValues>> Clocks =
            AccessTools.StaticFieldRefAccess<Dictionary<int, ChaosTimeValues>>(AccessTools.Field(typeof(ChaosStopwatch), "entries"));
        private static readonly Dictionary<Type, FieldInfo[]> _ofRelics = new Dictionary<Type, FieldInfo[]>();

        // Before the words of the others are read, but after the game's own work of this frame (NewOnes).
        private static void Init(BepInEx.Configuration.ConfigFile cfg) => Pump.Add(94, "lost time", Tick);

        // The clocks that began a moment ago, and when. One that began in a long frame, but late in it, has lost nothing (LostTime.Since), and on the host it is too far on.
        private struct Begun
        {
            public ChaosTimeValues Clock;
            public int AtMs;
            public float At; // in the time of the game's clocks
            public float Frame; // so much was counted of this frame or the one before, whichever was longer: what began it was perhaps due as much earlier
            public float Moved; // so far it has been set on, below 0: back
        }

        private const int NewMs = 1000;
        private static readonly Dictionary<ChaosTimeValues, Begun> _begun = new Dictionary<ChaosTimeValues, Begun>();
        private static readonly Queue<Begun> _inOrder = new Queue<Begun>();
        private static readonly NewOnes<ChaosTimeValues> _fresh = new NewOnes<ChaosTimeValues>(); // only of these is a part of the frame not theirs
        private static bool _late; // one of them began right after a long frame
        private static float _lastFrame; // so much was counted of the frame of the last Tick. A picture of the wizard moves on after the game has looked at it, so a cast ends one frame late

        private static void Patch(Harmony h)
        {
            h.Patch(AccessTools.Method(typeof(ChaosStopwatch), "Begin", new[] { typeof(float), typeof(bool), typeof(float), typeof(int), typeof(int) }),
                postfix: new HarmonyMethod(typeof(LostTimeSync), nameof(HasBegun)));
            h.Patch(AccessTools.Method(typeof(ChaosStopwatch), "Refresh"), postfix: new HarmonyMethod(typeof(LostTimeSync), nameof(BeganAnew)));
            h.Patch(AccessTools.Method(typeof(ChaosStopwatch), "Resume"), prefix: new HarmonyMethod(typeof(LostTimeSync), nameof(Stands)), postfix: new HarmonyMethod(typeof(LostTimeSync), nameof(GoesOn)));
        }

        private static void HasBegun(int __result) => Began(__result, NetManager.HeardAtMs);
        private static void BeganAnew(int __0) => Began(__0, NetManager.HeardAtMs);

        // The game may ask again and again whether a clock may go on: only one that stood begins anew.
        private static void Stands(int __0, out bool __state) => __state = Clocks().TryGetValue(__0, out var values) && values.paused;

        private static void GoesOn(int __0, bool __state)
        {
            if (__state) Began(__0, NetManager.HeardAtMs);
        }

        /// <summary>This clock began just now. atMs: the word of it came then, and perhaps waited while this game stood still.</summary>
        internal static void Began(int clock, int atMs)
        {
            if (!NetManager.IsConnected || !Clocks().TryGetValue(clock, out var values)) return;
            // On the host it begins now, however long the press that began it had been on its way.
            var begun = new Begun { Clock = values, AtMs = NetManager.IsHost ? NetManager.NowMs : atMs, At = StandingThings.Now(), Frame = Mathf.Max(Time.deltaTime, _lastFrame) };
            _fresh.Add(values);
            _late |= LostTime.SoonerFor(begun.Frame) > 0f;
            _begun[values] = begun;
            _inOrder.Enqueue(begun);
        }

        private static void ForgetOld()
        {
            while (_inOrder.Count > 0 && NetManager.HeardAtMs - _inOrder.Peek().AtMs > NewMs)
            {
                var old = _inOrder.Dequeue();
                if (_begun.TryGetValue(old.Clock, out var last) && last.AtMs == old.AtMs) _begun.Remove(old.Clock);
            }
        }

        // lost: by the own game, and how far this clock is set on for it.
        private static float Since(ChaosTimeValues clock, float lost)
        {
            if (!_fresh.Has(clock) || !_begun.TryGetValue(clock, out var begun)) return lost;
            float by = LostTime.Since(lost, (NetManager.HeardAtMs - begun.AtMs) / 1000f * Time.timeScale, StandingThings.Now() - begun.At, begun.Moved);
            begun.Moved += by;
            _begun[clock] = begun;
            return by;
        }

        private static void Tick()
        {
            if (!NetManager.IsConnected) return;
            StageParts.Begin();
            if (_next.Count > 0) SetOnTheNext();
            SetOnWhatWasLost();
            if (_late && NetManager.IsHost) GiveWay();
            StageParts.Say();
            _late = false;
            _lastFrame = Time.deltaTime;
            _fresh.Looked();
            ForgetOld(); // after a long frame all of it is old, and was needed just now
        }

        private static void SetOnWhatWasLost()
        {
            PayOwed();
            StageParts.Done("owed");
            float lost = LostTime.Of(Time.unscaledDeltaTime, Time.timeScale, Time.deltaTime);
            if (lost <= 0f)
            {
                if (Time.deltaTime >= LostTime.LeastSec && _fresh.Count > 0 && !ArriveTogether.Loading && !LoadingScreen.loading) SetBackWhatBeganLate();
                return;
            }
            if (ArriveTogether.Loading)
            {
                ArriveTogether.Clocks.Add(lost);
                return;
            }
            if (LoadingScreen.loading && !ArriveTogether.CameWithTheOthers) return; // the host tells what a newcomer has to know
            if (NetManager.IsHost)
            {
                SetBackWhatBeganLate();
                ArcanaRest.TellAll(lost);
            }
            else
            {
                foreach (var wizard in GameController.playerScripts)
                {
                    if (wizard == null) continue;
                    SetOn(wizard, lost);
                    SetOnStorm(wizard, lost);
                }
                StageParts.Done("wizards");
                var all = LastingThings.Scripts();
                SetOnStatuses(all, lost);
                StageParts.Done("statuses");
                MoveTold(null, lost);
                Owe(lost); // before their time is set on
                foreach (var wizard in GameController.playerScripts)
                    if (wizard != null) OweCast(wizard, lost, hosts: false);
                StageParts.Done("casts");
                SetOnThings(all, lost);
                StageParts.Done("things");
            }
            Plugin.Log.LogInfo($"[Clocks] This game stood still: {lost:F2} s that it did not count");
            StageParts.Done("log");
        }

        // A long frame, counted or not, and on either side: what began late in it. Of the older clocks none changes.
        private static void SetBackWhatBeganLate()
        {
            foreach (var wizard in GameController.playerScripts)
            {
                if (wizard == null) continue;
                bool guests = NetManager.IsHost && wizard.playerID != NetManager.OwnSlot;
                foreach (var arcana in PlayerStateSync.ArcanaOf(wizard))
                    foreach (int clock in Of(arcana))
                        // A guest's press had waited for the host's frame, so the cooldown over there began before: no reason to make the host's longer.
                        if (!(guests && arcana.cooldownRef != null && clock == arcana.cooldownRef.remainingTimeStopwatchID)) Move(clock, 0f, arcana);
                foreach (int clock in OfTheRest(wizard)) Move(clock, 0f);
                SetOnStorm(wizard, 0f);
            }
            StageParts.Done("wizards");
            SetOnAllAround(0f);
        }

        /// <summary>What hangs on wizards and enemies, and what somebody made.</summary>
        internal static void SetOnAllAround(float sec)
        {
            var all = LastingThings.Scripts();
            SetOnStatuses(all, sec);
            StageParts.Done("statuses");
            SetOnThings(all, sec);
            StageParts.Done("things");
        }

        // Host: the cooldowns of the guests' arcana that began right after a long frame.
        private static void GiveWay()
        {
            foreach (var wizard in GameController.playerScripts)
            {
                if (wizard == null || wizard.playerID == NetManager.OwnSlot) continue;
                foreach (var arcana in PlayerStateSync.ArcanaOf(wizard))
                {
                    if (arcana == null || arcana.cooldownRef == null || arcana.isUltimate) continue;
                    int clock = arcana.cooldownRef.remainingTimeStopwatchID;
                    if (!Clocks().TryGetValue(clock, out var values) || !_fresh.CameSinceTheLook(values) || !_begun.ContainsKey(values)) continue;
                    float sooner = LostTime.SoonerFor(_begun[values].Frame);
                    if (sooner <= 0f) continue;
                    ChaosStopwatch.ReduceTimeRemaining(clock, sooner);
                    Plugin.Log.LogInfo($"[Clocks] P{wizard.playerID}: {arcana.skillID} is ready {sooner:F2} s sooner, its cast ended in a long frame of this game");
                }
            }
        }

        private static HashSet<int> _beforeLoad = new HashSet<int>();

        /// <summary>What begins from now on begins after the long frames of the load, or in the middle of them.</summary>
        internal static void LoadBegins() => _beforeLoad = Clocks() != null ? new HashSet<int>(Clocks().Keys) : new HashSet<int>();

        /// <summary>Guest: everybody is in the new level, and this game counted so much less of the load than the host's (below 0: more).</summary>
        internal static void AfterLoad(float behind)
        {
            if (GameController.playerScripts != null)
                foreach (var wizard in GameController.playerScripts)
                {
                    if (wizard == null) continue;
                    foreach (int clock in Of(wizard))
                        if (_beforeLoad.Contains(clock)) Move(clock, behind);
                    MoveStatuses(wizard, behind);
                }
            Plugin.Log.LogInfo($"[Clocks] This game counted {Mathf.Abs(behind):F2} s {(behind > 0f ? "less" : "more")} of the load than the host's");
        }

        private static void OnSessionEnd()
        {
            IsMoving = false;
            _beforeLoad = new HashSet<int>();
            _owed.Clear();
            _next.Clear();
            _begun.Clear();
            _inOrder.Clear();
            _fresh.Clear();
            _late = false;
            _lastFrame = 0f;
        }

        // Guest: what an arcana made should have ended while this game stood still. It ends now, and its cooldown begins only then: so much of that is over already.
        // The same for a cast that was under way, as its cooldown or its buff begins. Sec below 0: the host's game stood still, and that clock begins there only later.
        private struct Owed
        {
            public Player.SkillState Arcana;
            public float Sec, Until;
            public ushort Cast; // that number, or it is another one's clock
            public float EndsAt; // in this game's time, by the host's word; then Sec says nothing. 0 = not told
            public int Said; // the clock that the host's word began here, 0 = none: the game's own is another one
        }

        private const float OwedSec = 1f; // the game looks every 0.15 s whether the orbitals are gone
        private const float AtOnceSec = 0.2f; // it knows that the thing is gone, and begins the cooldown in this frame or the next
        private static readonly List<Owed> _owed = new List<Owed>();

        private static void Owe(float lost)
        {
            foreach (var wizard in GameController.playerScripts)
                if (wizard != null)
                    foreach (var arcana in PlayerStateSync.ArcanaOf(wizard))
                        if (arcana?.cooldownRef != null && arcana.cooldownRef.Ready && LastingThings.CooldownComesIn(arcana) is float left && left < lost)
                            _owed.Add(new Owed { Arcana = arcana, Sec = lost - left, Until = Time.time + OwedSec, Cast = AttackDice.CastNumber(arcana) });
        }

        // The arcana that this wizard is casting, if the clock that comes of it has not begun.
        private static void OweCast(Player wizard, float lost, bool hosts)
        {
            if (wizard.fsm == null || !(wizard.fsm.currentState is Player.SkillState arcana) || arcana.cooldownRef == null || arcana.isUltimate) return;
            if (Runs(FirstClock(arcana)) || IsTold(arcana) || LastingThings.CooldownComesIn(arcana) != null) return;
            float sec = LostTime.OfACooldown(hosts, lost, AttackDice.CastAgo(arcana), null, arcana.isHoldSkill && (hosts || !arcana.holdReleased));
            if (sec != 0f) _owed.Add(new Owed { Arcana = arcana, Sec = sec, Until = Time.time + OwedSec, Cast = AttackDice.CastNumber(arcana) });
        }

        // The cooldown, or the buff before it.
        private static int FirstClock(Player.SkillState arcana) =>
            arcana is Player.UseBuffSkill || arcana is Player.UseAeroRing ? RefusedCasts.BuffClock(arcana) ?? 0 : arcana.cooldownRef.remainingTimeStopwatchID;

        private static bool Runs(int clock) => Clocks().ContainsKey(clock) && ChaosStopwatch.GetRemainingTime(clock) > 0f;

        /// <summary>Guest: the cooldown of this arcana is what the host says, and nothing is to be set on any more.</summary>
        internal static void IsPaid(Player.SkillState arcana) => _owed.RemoveAll(one => ReferenceEquals(one.Arcana, arcana));

        /// <summary>Guest: on the host the cooldown of this cast runs already, and ends in so many seconds. Here the cast goes on.</summary>
        internal static void EndsIn(Player.SkillState arcana, float sec)
        {
            IsPaid(arcana);
            _owed.Add(new Owed { Arcana = arcana, EndsAt = Time.time + sec, Until = Time.time + OwedSec, Cast = AttackDice.CastNumber(arcana) });
        }

        /// <summary>
        /// Guest: a cooldown began here by the host's word. A Void Shift knows that it is over a moment before the game begins its cooldown. If the word came in between, the
        /// game began the whole cooldown over it, 1 s too much (stood-clocks 2026-12-29_14-47-59).
        /// </summary>
        internal static void MayBeginAnew(Player.SkillState arcana, float sec) => _owed.Add(new Owed
        {
            Arcana = arcana, EndsAt = Time.time + sec, Said = arcana.cooldownRef.remainingTimeStopwatchID, Until = Time.time + AtOnceSec, Cast = AttackDice.CastNumber(arcana),
        });

        private static bool IsTold(Player.SkillState arcana) => _owed.Exists(one => one.EndsAt != 0f && ReferenceEquals(one.Arcana, arcana));

        // sec above 0: this game stood still; below 0: the host's.
        private static void MoveTold(Player? of, float sec)
        {
            for (int i = 0; i < _owed.Count; i++)
            {
                var one = _owed[i];
                if (one.EndsAt == 0f || of != null && one.Arcana.parent != of) continue;
                one.EndsAt -= sec;
                _owed[i] = one;
            }
        }

        private static void PayOwed()
        {
            for (int i = _owed.Count - 1; i >= 0; i--)
            {
                var one = _owed[i];
                bool same = one.Arcana.parent != null && one.Arcana.cooldownRef != null && AttackDice.CastNumber(one.Arcana) == one.Cast;
                bool told = one.EndsAt != 0f; // of the cooldown, not of the buff before it
                int clock = !same ? 0 : told ? one.Arcana.cooldownRef!.remainingTimeStopwatchID : FirstClock(one.Arcana);
                float? off = same ? LostTime.TakesOff(Runs(clock), clock, one.Said, Runs(clock) ? ChaosStopwatch.GetRemainingTime(clock) : 0f, told ? one.EndsAt - Time.time : (float?)null, one.Sec) : null;
                if (off != null) Shift(clock, off.Value);
                if (off != null || !same || Time.time > one.Until) _owed.RemoveAt(i);
                else if (told ? LateCooldowns.IsToCome(one.Arcana) : ReferenceEquals(one.Arcana.parent!.fsm?.currentState, one.Arcana) || LastingThings.CooldownComesIn(one.Arcana) != null)
                {
                    one.Until = Time.time + OwedSec; // the cast, or what it made, goes on
                    _owed[i] = one;
                }
            }
        }

        /// <summary>Guest: the host's game stood still. wizard: null = it is not here yet. One that has just been made has no clocks, and there is nothing to set back.</summary>
        internal static void HostLost(Player? wizard, int slot, float lost)
        {
            if (wizard != null)
            {
                MoveTold(wizard, -lost);
                OweCast(wizard, lost, hosts: true);
                SetOn(wizard, -lost);
                SetOnStorm(wizard, -lost);
            }
            if (slot != 0) return; // once
            SetOnAllAround(-lost);
        }

        // sec below 0: back.
        private static void SetOn(Player wizard, float sec)
        {
            foreach (var arcana in PlayerStateSync.ArcanaOf(wizard))
                foreach (int clock in Of(arcana)) Move(clock, sec, arcana);
            foreach (int clock in OfTheRest(wizard)) Move(clock, sec);
        }

        // The swords of a storm that are still to come (StormPace). sec below 0: back, but no further than it has fallen here.
        private static void SetOnStorm(Player wizard, float sec)
        {
            if (sec < 0f) sec = -LostTime.Longer(StormPace.Ran(wizard), -sec);
            foreach (var clock in StormPace.ClocksOf(wizard))
            {
                float by = sec < 0f ? sec : Since(clock, sec);
                if (clock.useInterval) clock.endTime = StandingThings.Now() + OverdueSteps.SetOn(by, clock.intervalTime, clock.endTime - StandingThings.Now(), ref clock.intervalsRemaining, ref clock.charges);
                else clock.endTime -= by;
            }
        }

        private static void SetOnStatuses(MonoBehaviour[] all, float sec)
        {
            foreach (var wizard in GameController.playerScripts)
                if (wizard != null) MoveStatuses(wizard, sec);
            foreach (var one in all)
                if (one is Enemy enemy && enemy != null) MoveStatuses(enemy, sec);
        }

        // An axe was gone, and its arcana ready again, 1.2 s before the host's (moments-3 2026-12-29_03-18-40).
        private static void SetOnThings(MonoBehaviour[] all, float sec)
        {
            foreach (var one in LastingThings.Clocks(all))
            {
                float by = sec;
                float? ran = sec < 0f ? one.Clocks.Where(c => !c.paused).Max(c => LastingThings.Ran(c)) : null;
                var pair = LastingThings.PairOf(one.Thing);
                var first = pair?.First(one.Thing);
                if (pair != null && ran != null) ran = LostTime.RanInAll(ran.Value, pair.FirstLasts(one.Thing), first == null && pair.Second(one.Thing) != null);
                if (ran != null) by = -LostTime.Longer(ran.Value, -sec); // no longer than it has been here
                foreach (var clock in one.Clocks) SetOn(clock, by);
                if (sec > 0f && first != null && first.endTime < StandingThings.Now()) _next.Add(new Next { Thing = one.Thing, Pair = pair!, OverAt = first.endTime });
            }
        }

        // Things whose first clock should have been over while this game stood still. The game sees that only now, and then the second one begins (LostTime.OfTheNext).
        private struct Next
        {
            public MonoBehaviour Thing;
            public LastingThings.Pair Pair;
            public float OverAt;
        }

        private static readonly List<Next> _next = new List<Next>();

        private static void SetOnTheNext()
        {
            for (int i = _next.Count - 1; i >= 0; i--)
            {
                var one = _next[i];
                bool gone = one.Thing == null;
                var second = gone ? null : one.Pair.Second(one.Thing!);
                if (!gone && second == null) continue; // it begins within a frame or two, or the thing goes
                _next.RemoveAt(i);
                if (second == null || second.paused) continue;
                float begun = second.useInterval ? StandingThings.Now() : second.endTime - second.timeVal;
                float by = LostTime.OfTheNext(one.OverAt, begun, second.useInterval ? float.MaxValue : second.timeVal);
                SetOnRaw(second, by);
                Plugin.Log.LogInfo($"[Clocks] {one.Pair.Kind.Name}: what comes next should have begun {by:F2} s ago, while this game stood still");
            }
        }

        private static void SetOn(ChaosTimeValues clock, float sec)
        {
            if (clock.paused) return;
            if (sec >= 0f) sec = Since(clock, sec);
            SetOnRaw(clock, sec);
        }

        private static void SetOnRaw(ChaosTimeValues clock, float sec)
        {
            if (sec > 0f && clock.useInterval)
            {
                float next = clock.endTime - StandingThings.Now();
                clock.intervalsRemaining -= LostTime.MissedTicks(sec, clock.intervalTime, clock.intervalsRemaining, ref next);
                clock.endTime = StandingThings.Now() + next;
            }
            else clock.endTime -= sec;
        }

        private static IEnumerable<int> Of(Player wizard) => PlayerStateSync.ArcanaOf(wizard).SelectMany(arcana => Of(arcana)).Concat(OfTheRest(wizard));

        private static IEnumerable<int> Of(Player.SkillState? arcana)
        {
            if (arcana == null) yield break;
            if (arcana.cooldownRef != null && !arcana.isUltimate) yield return arcana.cooldownRef.remainingTimeStopwatchID;
            if (arcana.cooldownRef != null && arcana.isChargeSkill) yield return arcana.cooldownRef.delayStopwatchID; // the pause between two charges
            if (RefusedCasts.BuffClock(arcana) is int buff) yield return buff;
            if (arcana is Player.SummonDecoyDash decoy) yield return RefusedCasts.HiddenClock(decoy); // nobody sees the wizard for so long
        }

        private static IEnumerable<int> OfTheRest(Player wizard)
        {
            if (wizard.health != null) yield return (int)Shield.GetValue(wizard.health);
            if (wizard.inventory == null) yield break;
            foreach (var relic in wizard.inventory.itemDict.Values)
                foreach (var field in ClocksOf(relic.GetType()))
                    if (field.GetValue(relic) is ChaosQuickStopwatch clock) yield return clock.ID;
        }

        private static FieldInfo[] ClocksOf(Type relic)
        {
            if (_ofRelics.TryGetValue(relic, out var known)) return known;
            var fields = new List<FieldInfo>();
            for (var type = relic; type != null && type != typeof(Item); type = type.BaseType)
                fields.AddRange(AccessTools.GetDeclaredFields(type).Where(f => !f.IsStatic && f.FieldType == typeof(ChaosQuickStopwatch)));
            return _ofRelics[relic] = fields.ToArray();
        }

        // of: the arcana whose clock it is.
        private static void Move(int clock, float sec, Player.SkillState? of = null)
        {
            if (!Clocks().TryGetValue(clock, out var values)) return; // run out
            if (sec < 0f) sec = LostTime.OfACooldown(true, -sec, of != null ? AttackDice.CastAgo(of) : null, values.timeVal - ChaosStopwatch.GetRemainingTime(clock), of != null && of.isHoldSkill);
            else sec = Since(values, sec);
            Shift(clock, sec);
        }

        /// <summary>A clock is put right here for time that this game lost. The host's was not shortened, so SkillCharges must not count it.</summary>
        internal static bool IsMoving { get; private set; }

        private static void Shift(int clock, float sec)
        {
            IsMoving = true;
            try { ChaosStopwatch.ReduceTimeRemaining(clock, sec); }
            finally { IsMoving = false; }
        }

        private static void MoveStatuses(Entity on, float sec)
        {
            if (on.dotManager == null) return;
            foreach (int clock in EnemyStatusSync.ClocksOn(on.dotManager))
            {
                if (!Clocks().TryGetValue(clock, out var values)) continue;
                float by = sec;
                if (sec >= 0f) by = Since(values, sec);
                else if (_begun.TryGetValue(values, out var begun)) by = -LostTime.Longer((NetManager.HeardAtMs - begun.AtMs) / 1000f, -sec); // no longer than it has been here
                MoveStatus(clock, values, by);
            }
        }

        private static void MoveStatus(int clock, ChaosTimeValues values, float by)
        {
            if (by > 0f && values.useInterval)
            {
                float next = ChaosStopwatch.GetRemainingTime(clock), before = next;
                values.intervalsRemaining -= LostTime.MissedTicks(by, values.intervalTime, values.intervalsRemaining, ref next);
                ChaosStopwatch.ReduceTimeRemaining(clock, before - next);
            }
            else ChaosStopwatch.ReduceTimeRemaining(clock, by);
        }
    }
}
