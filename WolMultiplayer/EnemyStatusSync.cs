using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Enemies that burn, are slowed, shocked, poisoned or rooted. Whether a hit does that is decided in the part of
    // Health.TakeDamage that a guest skips for enemies (HitEffects), so a guest saw their health go down without any flames.
    // A guest rolls for none of it (StatusDice): the game does that for every screen's blow on a prop too, and an icicle burnt on one screen
    // only (refused-sweep-fire 2026-12-28_10-33-02, 149.3 s).
    // Now the host says so and the guest's copy gets the same. Its ticks are hits of the guest's own copy: they show, the
    // damage is the host's. It ends by itself after the same time, or with the enemy.
    // A practice dummy that is this screen's own (TrainingDummies.IsOwn) has nobody who tells of it: with that they froze, burnt and slowed down on the host's screen
    // only (swap-press 2026-12-28_13-55-40, 10.7 s: ten in ice there, none on the guest's). Every screen rolls for such a one, with the same dice.
    // A guest that joins or comes back is told of all that runs already, on enemies and on wizards, once it is in the level. A slowed or
    // rooted wizard of its own would otherwise walk on there and be pulled back.
    // It is told of the end of each of these as well. An arcana can wash a status off, a second arrow of Cupid ends the first one's charm, and a buff washes it off for
    // as long as it lasts: what does that began before the guest was there, so its copy does not do it.
    [ModFeature]
    internal static class EnemyStatusSync
    {
        private const string RootId = "RootStatus"; // as in Health.HandleRootStatusEffect

        private static readonly EarlyNews<EnemyStatus> _news = new EarlyNews<EnemyStatus>(most: 256); // all that runs is told in one frame
        private static readonly AccessTools.FieldRef<DoTEffect, string> CategoryOf = AccessTools.FieldRefAccess<DoTEffect, string>("category");
        private static readonly AccessTools.FieldRef<DoTEffect, float> IntervalOf = AccessTools.FieldRefAccess<DoTEffect, float>("damageInterval");
        private static readonly AccessTools.FieldRef<DoTEffect, Entity> AttackerOf = AccessTools.FieldRefAccess<DoTEffect, Entity>("attackEntity");
        private static readonly AccessTools.FieldRef<DoTEffect, int> ClockOf = AccessTools.FieldRefAccess<DoTEffect, int>("damageStopwatchID");
        private static readonly AccessTools.FieldRef<DoTEffect, bool> IsFirstHit = AccessTools.FieldRefAccess<DoTEffect, bool>("firstHit");
        private static readonly AccessTools.FieldRef<DoTEffect, bool> HitsOf = AccessTools.FieldRefAccess<DoTEffect, bool>("useInterval");
        private static readonly AccessTools.FieldRef<ElementalWeaknessDotEffect, ElementType> ElementOf = AccessTools.FieldRefAccess<ElementalWeaknessDotEffect, ElementType>("element");
        private const float WeakBy = 0.2f, HarmBy = 0.1f; // as Ward and ChaosWard have them
        private static readonly AccessTools.FieldRef<MindControlCloudDotEffect, bool> IsFaster = AccessTools.FieldRefAccess<MindControlCloudDotEffect, bool>("applyBuffs");
        internal static readonly AccessTools.FieldRef<DoTManager, Dictionary<string, DoTEffect>> RunningOn =
            AccessTools.FieldRefAccess<DoTManager, Dictionary<string, DoTEffect>>("dotDict");

        private static void Init(BepInEx.Configuration.ConfigFile cfg)
        {
            NetManager.Handle(MsgType.EnemyStatus, (from, data) =>
            {
                var status = EnemyStatusWire.Read(data);
                status.HeardMs = NetManager.HeardAtMs;
                // The blow that sets a prop on fire may break it too, and that word is acted on as it comes: the flame would find nothing (helpers 2026-12-29_11-56-16, 644.3 s).
                if (status.OnProp) Show(status);
                else _news.Add(status, Time.unscaledTime);
            });
            Pump.Add(652, "status of enemies", Tick); // after the news of spawns and deaths
        }

        // The methods of the game in which the dice fall. Water's is the one that they ask: it freezes.
        private static readonly string[] Rolls =
        {
            "HandleChaosStatusEffect", "HandleFireStatusEffect", "HandleAirStatusEffect", "HandleEarthStatusEffect", "HandleLightningStatusEffect",
            "HandleRootStatusEffect", "CheckFreezeChance",
        };

        private static void Patch(Harmony h)
        {
            h.Patch(AccessTools.Method(typeof(DoTManager), "AddDot"), postfix: new HarmonyMethod(typeof(EnemyStatusSync), nameof(Added)));
            // PatchCheck (Statuses.cs) reads here which attacks are the host's in this; every other one that gives a status needs its reason there.
            foreach (var ward in new[] { typeof(Ward), typeof(ChaosWard) })
                h.Patch(AccessTools.DeclaredMethod(ward, "OnTargetHit"), prefix: new HarmonyMethod(typeof(EnemyStatusSync), nameof(MayMark)));
            h.Patch(AccessTools.DeclaredMethod(typeof(CreepingTendril), "OnTargetEntHit"), prefix: new HarmonyMethod(typeof(EnemyStatusSync), nameof(MayMark)));
            foreach (string roll in Rolls)
                h.Patch(AccessTools.DeclaredMethod(typeof(Health), roll), prefix: new HarmonyMethod(typeof(EnemyStatusSync), nameof(MayRoll)),
                    finalizer: new HarmonyMethod(typeof(EnemyStatusSync), nameof(HasRolled)));
        }

        // Whom a ward touches at its edge is not the same on every screen: a lightning blow threw two knights clear of it on the host, and on both guests they were
        // weak to earth for two seconds (moments-random 2026-12-29_01-55-47, 303.3 s). The host says so now.
        // The same for the hold of a Creeping Tendril, ten blows in 2.6 s. A guest's cast that the host refused left it on a knight on both guests (moments-3
        // 2026-12-29_04-39-45, 23.1 s): the tendrils were taken back, the hold was not. Where only the host's tendril touched the knight, the guest's grew on from it at the
        // host's word and gave it none (spells-water 2026-12-29_11-59-11, 155.0 s).
        private static bool MayMark(object __instance, Entity __0)
        {
#if DEBUG
            if (ArcanaMeets.Blind >= 0 && __instance is CreepingTendril && ArcanaMeets.CasterOf(__instance) == ArcanaMeets.Blind) return false; // for the test: it touches nobody
#endif
            return !NetManager.IsConnected || NetManager.IsHost || __0 == null || !HostTellsOf(__0);
        }

        // Not of a practice dummy that only this screen has (TrainingDummies.IsOwn): it has no number.
        private static bool HostTellsOf(Entity on) => on is Player || on is Destructible || on.GetComponent<EnemyNetId>() != null;

        private static bool MayRoll(Health __instance, Player ___playerEntity, MethodBase __originalMethod, ref bool __result, out object? __state)
        {
            __state = null;
            var dummy = __instance.entityScript is TrainingDummy own && TrainingDummies.IsOwn(own) ? own : null;
            if (!StatusDice.MayRoll(NetManager.IsConnected, NetManager.IsHost, ___playerEntity != null, dummy != null))
            {
                __result = false;
                return false;
            }
            if (dummy == null || !NetManager.SessionActive || __instance.lastAttack == null) return true;
            __state = Random.state;
            var rolls = DiceOf(dummy, __instance.lastAttack);
            Random.InitState(rolls.SeedFor(__originalMethod.Name));
            rolls.Rolled(__originalMethod.Name); // each blow of the cast, whether it can leave that or not
            return true;
        }

        private static void HasRolled(object? __state)
        {
            if (__state != null) Random.state = (Random.State)__state;
        }

        private sealed class DummyDice
        {
            public CastId Cast;
            public AttackRolls Rolls = null!;
        }

        private static readonly Dictionary<string, DummyDice> _dummies = new Dictionary<string, DummyDice>(); // by dummy, wizard and attack

        // The last cast of that arcana. What no button has, a burn's own hits for one, counts on from blow to blow.
        private static AttackRolls DiceOf(TrainingDummy dummy, AttackInfo blow)
        {
            var wizard = blow.entity as Player;
            int slot = wizard != null ? wizard.playerID : NetManager.MaxSlots;
            var cast = wizard == null ? default(CastId)
                : AttackDice.LastCast(slot, System.Array.FindIndex(wizard.assignedSkills, one => one != null && one.skillID == blow.skillID));
            string key = dummy.GetInstanceID() + " " + slot + " " + blow.skillID;
            if (!_dummies.TryGetValue(key, out var dice)) _dummies[key] = dice = new DummyDice();
            if (dice.Rolls == null || dice.Cast.Press != cast.Press || dice.Cast.Number != cast.Number)
            {
                Vector2 home = dummy.myOrigin;
                dice.Cast = cast;
                dice.Rolls = AttackRolls.OnDummy(slot, cast.Press, cast.Number, blow.skillID ?? "", PlaceSeed.Of("dummy", home.x, home.y));
            }
            return dice.Rolls;
        }

        /// <summary>A cast begins under the name of one that never was: its blows on a dummy roll from the beginning, as the host's do.</summary>
        internal static void NamedAgain(int slot, CastId cast)
        {
            string by = " " + slot + " ";
            foreach (var dice in _dummies)
                if (dice.Value.Cast.Equals(cast) && dice.Key.Contains(by)) dice.Value.Rolls = null!;
        }

        // Host: what a guest that has just arrived was told of, until it is over.
        private struct Told
        {
            internal int Slot;
            internal Entity On;
            internal string Id; // of the status, on this one
            internal EnemyStatus Status;
        }

        private static readonly List<Told> _told = new List<Told>();
#if DEBUG
        /// <summary>Host: a guest that joined has been told of what runs, and some of that runs still.</summary>
        internal static bool HasTold => _told.Count > 0;
#endif

        private static void OnPeerLeft(int slot) => _told.RemoveAll(one => one.Slot == slot);

        private static void OnSceneLoaded(string scene) => Forget();

        private static void OnSessionEnd() => Forget();

        private static void Forget()
        {
            _news.Clear();
            _dummies.Clear();
            _told.Clear();
        }

        // Host.
        private static void Added(Entity ___entity, DoTEffect __0, Dictionary<string, DoTEffect> ___dotDict)
        {
            if (!NetManager.SessionActive || !NetManager.IsHost || ___entity == null || __0 == null) return;
            // Of one that ran already the game only makes the time longer: whose it is and what it does stay.
            if (!___dotDict.TryGetValue(__0.ID, out var runs) || !EnemyStatus.Counts(runs.skillLevel, __0.skillLevel)) return;
            bool again = !ReferenceEquals(runs, __0);
            var enemy = ___entity.GetComponent<EnemyNetId>();
            if (enemy != null)
            {
                if (Describe(runs, enemy.Id) is EnemyStatus status && status.ToAll) Tell(status, __0, again);
            }
            else if (___entity is Destructible prop)
            {
                if (OfProp(runs, prop) is EnemyStatus status && status.ToAll) Tell(status, __0, again);
            }
            // What a blow leaves on a wizard every screen gives it as it shows the host's blow (WizardHitSync).
            else if (___entity is Player wizard && Describe(runs, wizard.playerID) is EnemyStatus status && status.ByTouch)
            {
                status.OnWizard = true;
                Tell(status, __0, again);
            }
        }

        private static void Tell(EnemyStatus status, DoTEffect brought, bool again)
        {
            status.Again = again;
            status.RootSec = IntervalOf(brought); // for so long from now
            NetManager.SendMsg(MsgType.EnemyStatus, EnemyStatusWire.Write(status));
        }

        private static EnemyStatus? OfProp(DoTEffect running, Destructible prop)
        {
            if (!(Describe(running, 0) is EnemyStatus status)) return null;
            var home = PropSync.HomeOf(prop);
            status.OnProp = true;
            status.PropX = home.x;
            status.PropY = home.y;
            return status;
        }

        private static EnemyStatus? Describe(DoTEffect status, int on)
        {
            if (!(KindOf(status) is StatusKind kind)) return null;
            if (status is MindControlCloudDotEffect charm)
                return new EnemyStatus { Enemy = (ushort)on, Kind = kind, Level = (byte)(IsFaster(charm) ? 1 : 0), By = EnemyStatus.NoWizard, Category = "" };
            if (kind == StatusKind.Lock) return new EnemyStatus { Enemy = (ushort)on, Kind = kind, By = EnemyStatus.NoWizard, Category = "" };
            var wizard = AttackerOf(status) as Player;
            return new EnemyStatus
            {
                Enemy = (ushort)on, Kind = kind, Level = status is ElementalWeaknessDotEffect weak ? (byte)ElementOf(weak) : WireFit.Byte("level of an effect", status.skillLevel),
                By = wizard != null ? (byte)wizard.playerID : EnemyStatus.NoWizard, Category = CategoryOf(status) ?? "",
                RootSec = IntervalOf(status)
            };
        }

        // Host: a guest that joined or came back is in the level now.
        internal static void TellOfRunning(int slot)
        {
            int told = 0;
            foreach (var enemy in EnemyStateSync.Puppets) told += TellOfRunning(slot, enemy.Entity, enemy.Id, onWizard: false);
            foreach (var wizard in GameController.playerScripts)
                if (wizard != null) told += TellOfRunning(slot, wizard, wizard.playerID, onWizard: true);
            foreach (var prop in SceneLook.All<Destructible>()) told += TellOfRunning(slot, prop, 0, onWizard: false);
            if (told > 0) Plugin.Log.LogInfo($"[Status] Told slot {slot} of {told} that run already");
        }

        private static int TellOfRunning(int slot, Entity on, int id, bool onWizard)
        {
            if (!CanHave(on)) return 0;
            int told = 0;
            foreach (var running in RunningOn(on.dotManager).Values)
            {
                if (!((on is Destructible prop ? OfProp(running, prop) : Describe(running, id)) is EnemyStatus status)) continue;
                status.OnWizard = onWizard;
                if (!HowLong(running, ref status)) continue;
                NetManager.SendToSlot(slot, MsgType.EnemyStatus, EnemyStatusWire.Write(status));
                _told.Add(new Told { Slot = slot, On = on, Id = running.ID, Status = status });
                told++;
            }
            return told;
        }

        // False: it is as good as over.
        private static bool HowLong(DoTEffect running, ref EnemyStatus status)
        {
            int clock = ClockOf(running);
            bool hits = HitsOf(running);
            status.Runs = true;
            // The game's number still has the hit that is due in this very frame. Sec goes to the one after it, so with it the status lasted one hit too long (clear-view-versus 2027-01-02_01-38-38, 61.1 s).
            status.Ticks = hits ? WireFit.Byte("hits an effect has left", ChaosStopwatch.GetRemainingIntervals(clock) - ChaosStopwatch.GetRemainingCharges(clock)) : (byte)0;
            status.Sec = Mathf.Max(0f, ChaosStopwatch.GetRemainingTime(clock));
            return hits ? status.Ticks > 0 : status.Sec > 0f;
        }

        /// <summary>What is left of a status on this wizard, as a joiner is told of it; null: nothing. RootSec: the time between two of its hits.</summary>
        internal static EnemyStatus? LeftOf(DoTEffect running, int slot)
        {
            if (!(Describe(running, slot) is EnemyStatus status) || !HowLong(running, ref status)) return null;
            status.OnWizard = true;
            return status;
        }

        /// <summary>Guest: a status that a cast had washed off this wizard goes on. False: the wizard has died, or has another one of that kind by a blow since.</summary>
        internal static bool GoOn(Player wizard, EnemyStatus status)
        {
            if (!CanHave(wizard)) return false;
            foreach (var running in RunningOn(wizard.dotManager).Values)
                if (KindOf(running) == status.Kind)
                {
                    if (LeftOf(running, wizard.playerID) != null) return false;
                    EndFirst(wizard.dotManager, running); // washed off in this very frame: the game has not put it away yet
                    break;
                }
            status.HeardMs = NetManager.HeardAtMs;
            Show(status);
            return true;
        }

        /// <summary>The clocks of all statuses that run on somebody.</summary>
        internal static int[] ClocksOn(DoTManager on) => RunningOn(on).Values.Select(status => ClockOf(status)).ToArray();

        private static bool CanHave(Entity? on) => on != null && on.dotManager != null && on.health != null && on.health.healthStat.CurrentValue > 0f;

        // What an attack puts on an enemy without Health.TakeDamage (the marks of a Chaos Lunge) each screen does by itself, also a charm and a lock on arcana. Of those only
        // somebody who joins is told: a charm lasts five minutes, and an enemy that fights for the wizards would still be their foe there, and a lock lasts 6 s. PatchCheck (Statuses.cs) has the others.
        internal static StatusKind? KindOf(DoTEffect status)
        {
            var type = status.GetType();
            return type == typeof(BurnDoTEffect) ? StatusKind.Burn : type == typeof(SlowDotEffect) ? StatusKind.Slow
                 : type == typeof(ShockDotEffect) ? StatusKind.Shock : type == typeof(PoisonDotEffect) ? StatusKind.Poison
                 : type == typeof(ChaosDotEffect) ? StatusKind.Chaos : type == typeof(RootDotEffect) ? StatusKind.Root
                 : type == typeof(MindControlCloudDotEffect) ? StatusKind.Charm
                 : type == typeof(ElementalWeaknessDotEffect) ? StatusKind.Weak : type == typeof(DamageTakenDotEffect) ? StatusKind.Harm
                 : type == typeof(CreepingTendrilDotEffect) ? StatusKind.Tendril
                 : type == typeof(SkillLockDotEffect) ? StatusKind.Lock : (StatusKind?)null;
        }

        // Host: the next hit of one that has none left comes at the same moment there.
        private static void TellOfEnded()
        {
            for (int i = _told.Count - 1; i >= 0; i--)
            {
                var one = _told[i];
                bool isThere = CanHave(one.On); // else it is gone there too, with all that was on it
                if (isThere && RunningOn(one.On.dotManager).ContainsKey(one.Id)) continue;
                _told.RemoveAt(i);
                if (!isThere) continue;
                one.Status.Ticks = 0;
                one.Status.Sec = 0f;
                NetManager.SendToSlot(one.Slot, MsgType.EnemyStatus, EnemyStatusWire.Write(one.Status));
            }
        }

        // Guest: the game takes it off in its own way.
        private static void End(DoTManager on, EnemyStatus over)
        {
            foreach (var running in RunningOn(on).Values)
                if (KindOf(running) == over.Kind && (over.Kind > StatusKind.Root || (CategoryOf(running) ?? "") == over.Category)
                    && !(running is ElementalWeaknessDotEffect weak && (byte)ElementOf(weak) != over.Level)) // an empowered ward gives two
                {
                    on.RemoveDot(running.ID);
                    return;
                }
        }

        /// <summary>Guest: this status is over on the host. It ends here at once, in the game's own way (DoTManager.Update), without touching the others.</summary>
        internal static void EndFirst(DoTManager on, DoTEffect over)
        {
            on.RemoveDot(over.ID); // stops its clock
            if (on.DotIsActive(over.ID)) return;
            on.AnnounceStatusEvent(over, false);
            RunningOn(on).Remove(over.ID);
        }

        private static void Tick()
        {
            if (_told.Count > 0) TellOfEnded();
            // Guest.
            if (_news.Count == 0) return;
            foreach (var status in _news.Take(Time.unscaledTime, ArrivalOf)) Show(status);
        }

        private static void Show(EnemyStatus status)
        {
            if (status.IsOver && status.OnWizard) StatusesBack.IsOver(status.Enemy, status.Kind);
            Entity? on = status.OnProp ? PropSync.StandingAt(new Vector2(status.PropX, status.PropY))
                       : status.OnWizard ? WizardOf(status.Enemy) : EnemyStateSync.EntityOf(status.Enemy);
            if (!CanHave(on))
            {
                // The guest's own wizard breaks a prop at once, and of two blows in one frame the first set the host's on fire (helpers-2 2026-12-29_17-27-24, 247.6 s): the flame
                // is not to be seen any more, but is heard as on the host. The same for an enemy that the next blow killed: here its health is gone, or it has died, before this
                // word is acted on (relics-4 2027-01-02_10-22-45, 103.9 s: a slow; clear-view-4p 2027-01-02_03-03-03, 81.4 s: the first of two fire blows lit it, the second killed it).
                if (status.SoundsNow && PlaceOfTheGone(status) is Vector2 place) Sound(status.Kind, place);
                return;
            }
            if (status.IsOver)
            {
                End(on!.dotManager, status);
                return;
            }
            var added = Create(status, on!, WizardOf(status.By)!);
            // The host tells of one only if nothing stronger ran there. Here it can run a moment longer, and the game would then leave this one out (StrongerStatus).
            // Not of what a joiner is told on a wizard: a stronger one there can be from a blow since.
            if (!(status.Runs && status.OnWizard) && RunningOn(on!.dotManager).TryGetValue(added.ID, out var before) && before.skillLevel > added.skillLevel) EndFirst(on.dotManager, before);
            if (EnemyStatus.IsHeard(status.Kind) && !status.SoundsNow) PropSync.Quietly(() => on!.dotManager.AddDot(added));
            else on!.dotManager.AddDot(added);
            if (status.Runs) SetClock(on!, added, status);
            if (!RunningOn(on!.dotManager).TryGetValue(added.ID, out var runs)) return;
            LostTimeSync.Began(ClockOf(runs), status.HeardMs);
        }

        private static Arrival ArrivalOf(EnemyStatus status)
        {
            if (status.OnProp) return Arrival.Here; // one that is not there has broken
            if (status.OnWizard) return WizardOf(status.Enemy) != null ? Arrival.Here : Arrival.ToCome;
            var arrival = EnemyStateSync.ArrivalOf(status.Enemy);
            return arrival == Arrival.Gone && EnemyStateSync.FellJustNow(status.Enemy, out _) ? Arrival.Here : arrival; // it is still heard
        }

        // Where something was that cannot have a status any more.
        private static Vector2? PlaceOfTheGone(EnemyStatus status)
        {
            if (status.OnProp)
            {
                var home = new Vector2(status.PropX, status.PropY);
                return PropSync.BrokeAt(home) ? home : (Vector2?)null;
            }
            if (status.OnWizard) return null;
            bool fell = EnemyStateSync.FellJustNow(status.Enemy, out var place);
            var enemy = EnemyStateSync.EntityOf(status.Enemy) ?? (fell ? EnemyStateSync.EntityOrFallen(status.Enemy) : null);
            return enemy != null ? (Vector2)enemy.transform.position : fell ? (Vector2)place : (Vector2?)null;
        }

        // As in BurnDoTEffect.Init, SlowDotEffect.PlayAudio, and InitDotVars of the other two.
        private static void Sound(StatusKind kind, Vector2 at)
        {
            if (kind == StatusKind.Chaos) SoundManager.PlayWithDistAndSPR("ChaosLightningCrackle", at, 1f);
            else if (kind == StatusKind.Poison) SoundManager.PlayAudioWithDistance("ImpactPoison", at, null, 24f, -1f, SoundManager.StandardPitchRange, false);
            else SoundManager.PlayAudioWithDistance(kind == StatusKind.Burn ? "FlameLight" : "SlowEffect", at, null, 24f, -1f, 1f, false);
        }

        private static Player? WizardOf(int slot)
        {
            var wizards = GameController.playerScripts;
            return wizards != null && slot < wizards.Length ? wizards[slot] : null;
        }

        // It has just begun here as a new one, or for longer again if a hit since the arrival had brought it already.
        private static void SetClock(Entity on, DoTEffect added, EnemyStatus status)
        {
            if (!RunningOn(on.dotManager).TryGetValue(added.ID, out var running) || running.skillLevel > added.skillLevel) return;
            int clock = ClockOf(running);
            if (HitsOf(running))
            {
                // Burn, poison and shock begin with a hit at once, and that one was long ago: with it the status hurt here too early, and was over one hit before the host's.
                while (ChaosStopwatch.CheckInterval(clock, true) == StopwatchState.Ready) { }
                IsFirstHit(running) = false;
                ChaosStopwatch.RefreshIntervals(clock, status.Ticks);
                ChaosStopwatch.Refresh(clock, status.Sec - IntervalOf(running)); // the game adds an interval
            }
            else ChaosStopwatch.Refresh(clock, status.Sec);
        }

        private static DoTEffect Create(EnemyStatus s, Entity enemy, Entity by)
        {
            switch (s.Kind)
            {
                case StatusKind.Burn: return new BurnDoTEffect(s.Category, s.Level, enemy, by);
                case StatusKind.Slow: return new SlowDotEffect(s.Category, s.Level, enemy, by);
                case StatusKind.Shock: return new ShockDotEffect(s.Category, s.Level, enemy, by);
                case StatusKind.Poison: return new PoisonDotEffect(s.Category, s.Level, enemy, by);
                case StatusKind.Weak: return new ElementalWeaknessDotEffect(enemy, (ElementType)s.Level, WeakBy, s.RootSec);
                case StatusKind.Harm: return new DamageTakenDotEffect(enemy, HarmBy, s.RootSec);
                case StatusKind.Tendril: return new CreepingTendrilDotEffect(s.Category, Player.UseCreepingTendril.staticID, s.Level, enemy, by);
                case StatusKind.Lock: return new SkillLockDotEffect(enemy, s.Sec);
                case StatusKind.Charm: return new MindControlCloudDotEffect(enemy, s.Sec, s.Level != 0);
                case StatusKind.Chaos: return new ChaosDotEffect(s.Category, s.Level, enemy, by);
                default: return new RootDotEffect(s.Category, RootId, s.Level, enemy, by, true, s.RootSec);
            }
        }
    }
}
