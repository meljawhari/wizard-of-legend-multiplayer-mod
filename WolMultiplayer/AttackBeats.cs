using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Diagnostics;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // A boss that dies in the middle of an attack has made as many parts of it on every screen: rocks, balls, slashes, waves, whatever they are.
    // A guest's copy is a little behind, so it goes on until it is as far as the host's was (LateAttack). By the time alone that is up to
    // a frame too long, and a part that the host never had could come in it: two guests saw one rock more (last-boss 2026-12-27_19-56-46).
    // So both count the beats of the attack (BeatCount), the death says how many there were (EnemyDeath.AttackSteps), and the copy does
    // not come to the next one. Between two beats it goes on as before, so what follows the last part is still seen.
    // If it was ahead already, as when the news of the death was lost once, the projectiles of the later beats go out.
    // Ordinary enemies' attacks are counted the same way, but only their death goes by it: a big ghoul struck once more and a blob spitter spat
    // once more on the guests, in six of eight playthroughs (package HIDDEN). A blow on them goes by the time as before.
    // Those of minions too, whose time can be up in the middle of an attack.
    // One for each such enemy, for the attack that it is in.
    internal sealed class AttackBeats
    {
        // The clocks and notes of one kind of attack. The numbers of the clocks are plain fields or in a ChaosQuickStopwatch.
        private sealed class Layout
        {
            public readonly List<AccessTools.FieldRef<object, int>> Clocks = new List<AccessTools.FieldRef<object, int>>();
            public readonly List<AccessTools.FieldRef<object, ChaosQuickStopwatch>> Quick = new List<AccessTools.FieldRef<object, ChaosQuickStopwatch>>();
            public readonly List<Func<object, bool>> Notes = new List<Func<object, bool>>();
            public readonly List<KeyValuePair<int, bool>> InStep = new List<KeyValuePair<int, bool>>(); // clocks looked at in FixedUpdate, and whether in Update as well
            public bool HasOwnNotes; // not only those that every attack of an enemy has
        }

        private struct Shot
        {
            public Component It; // a Projectile, or what else it struck with (EnemyStrikes.cs)
            public int Beat;
            public string Skill; // of the latter
            public float At;     // unscaled time
            public int Notes;    // of an earth minion's landing: with it the attack had so many
            public bool Known;   // the update that made it is over
            public bool Done, Over; // and the wind-up was complete then; its clock had run out
            public List<EnemyStrikes.Echo>? Echoes;
        }

        private static readonly Dictionary<Type, Layout> _layouts = new Dictionary<Type, Layout>();

        private IState? _attack;
        private Layout _layout = null!;
        private BeatCount _count = null!;
        private int _seen;
        /// <summary>When the attack began or came to its last beat or note (Time.time).</summary>
        internal float SteppedAt { get; private set; }
        private readonly List<Shot> _shots = new List<Shot>();
        private float? _doneAt, _overAt; // the wind-up was complete here; its clock had run out. Unscaled time
        private int _toKnow; // shots of the update that runs
        private bool _landed; // a coffin, in this attack
        private EarthExplosion? _blastBefore; // an earth minion's, from before it leapt in this attack
        private Health? _health; // of the enemy whose attack it is

        // By these a blow goes too. The attacks of zone enemies (thrown fire, ice around them, arrows) are no SkillState, so nothing said
        // that one had come off before the blow: a ball of fire flew and burnt on the host, and no guest saw it (package HIDDEN2).
        // Nor are those of minions: one of an earth summoner landed 1 ms before a wizard hit it, and what hurt there no guest saw (EFFECTS).
        internal static bool Counts(IState? state) => state is Boss.BossSkillState || state is ZoneEnemy.ZoneAttackState || IsMinions(state);

        private static bool IsMinions(IState? state) => state is EarthMinion.EarthMinionAttackState || state is FireMinion.FireMinionAttackState
            || state is WaterMinion.WaterMinionAttackState || state is WindMinion.WindMinionAttackState
            || state is LightningMinion.LightningMinionAttackState || state is ChaosMinion.ChaosMinionAttackState;

        // Ordinary enemies' attacks that strike or shoot again and again by one clock. A blow says how far these were too: all it said was that the attack had come off, and
        // the copy went on for a frame longer than the host's. A thunder rogue was hit in the frame before its next stab, and both guests saw one stab more
        // (playthrough-loop 2026-12-28_13-56-09, 1967.7 s). One cut off after its first shot lacked the others on a guest that was behind.
        internal static bool InParts(IState? state) => state is ThunderRogue.ThunderRogueTeleStrikeState || state is WindLancer.WindLancerWindFlurryState
            || state is WindRogue.WindRogueWindShurikenState || state is WindRogue.WindRogueSlicingBarrageState || state is ThunderArcher.ThunderArcherThunderSpreadState;

        // An earth minion's leap notes its landing nowhere else.
        private static readonly AccessTools.FieldRef<EarthMinion.EarthMinionAttackState, EarthExplosion> Blast =
            AccessTools.FieldRefAccess<EarthMinion.EarthMinionAttackState, EarthExplosion>("currentEX");
        private static readonly AccessTools.FieldRef<EarthMinion.EarthMinionAttackState, bool> Leapt =
            AccessTools.FieldRefAccess<EarthMinion.EarthMinionAttackState, bool>("windupComplete");

        // The last boss's grab puts orbs around him, and each strikes by its own clock. The attack notes that of the first one only, a frame later, and
        // in its strongest form of none. A blow right after a strike then came first on a guest, and nobody there saw what had hurt.
        private const int MostCoils = 15; // eight, or five times three
        private static readonly AccessTools.FieldRef<FinalBoss.FinalBossChaosGrabState, List<ChaosCoilOrb>> Coils =
            AccessTools.FieldRefAccess<FinalBoss.FinalBossChaosGrabState, List<ChaosCoilOrb>>("coList");
        private static readonly AccessTools.FieldRef<ChaosCoilOrb, bool> LetGo = AccessTools.FieldRefAccess<ChaosCoilOrb, bool>("coilCreated");
        private static readonly AccessTools.FieldRef<ChaosCoilOrb, MortalCoil> CoilOf = AccessTools.FieldRefAccess<ChaosCoilOrb, MortalCoil>("currentMC");
        private static readonly AccessTools.FieldRef<MortalCoil, bool> Strikes = AccessTools.FieldRefAccess<MortalCoil, bool>("attackStarted");

        private static readonly AccessTools.FieldRef<FrostZoneEnemy.FrostZoneAttackState, List<FrostStab>> Blades =
            AccessTools.FieldRefAccess<FrostZoneEnemy.FrostZoneAttackState, List<FrostStab>>("fsList");
        private static readonly AccessTools.FieldRef<FrostStab, bool> Swung = AccessTools.FieldRefAccess<FrostStab, bool>("attackCompleted");

        // The ice blades of a frost spirit swing 0.75 s after they came up, by a clock of their own, and the end of its attack takes them away. The host's swung in the frame in
        // which it died, the guest's were 14 ms short of it: no swing was heard there (last-shots-3 2026-12-30_23-07-28, 413.8 s). One that is gone by itself has swung.
        private static bool HaveSwung(FrostZoneEnemy.FrostZoneAttackState attack)
        {
            foreach (var blade in Blades(attack))
                if (blade == null || Swung(blade)) return true;
            return false;
        }

        // Also once it is over: the game takes the coil away, and then the orb.
        private static bool HasStruck(FinalBoss.FinalBossChaosGrabState grab, int number)
        {
            var orbs = Coils(grab);
            if (orbs.Count <= number) return false;
            var orb = orbs[number];
            return orb == null || LetGo(orb) && (CoilOf(orb) == null || Strikes(CoilOf(orb)));
        }

        // Volleys of mages and archers and the leaps of lancers.
        private static bool HasOwnSteps(IState? state) =>
            state is Mage.BaseSpreadShotState || state is Archer.ArcherAttackSkillState || state is Lancer.LancerLeapAttackState;

        // Those with their own steps do not count here.
        // A metal orb bursts in the frame after it was told to. The lightning boss died between the two: the host's three orbs went out, and on both guests they
        // burst first, up to a frame longer in it (playthrough-loop 2026-12-28_17-12-09, 1082.0 s). Which others count: tools/PatchCheck/SettingOff.cs.
        internal static bool CountsForDeath(IState? state) => state is ZoneEnemy.ZoneAttackState || IsMinions(state) || state is Enemy.SkillState
            && !HasOwnSteps(state)
            || state is Coffin.CoffinAttackState || state is OrbMetalFamiliar.BurstAttackState;

        /// <summary>A line that blinks as an archer aims, not a part of its attack. How often it has by then is a matter of frames: a super archer's copy had blinked once more than the host's,
        /// counted as further on, and never let its fan of arrows go; in another try once less, and it waited 0.3 s in vain (last-shots 2026-12-28_23-41-39). Which attacks
        /// have such a thing: tools/PatchCheck/Blinking.cs.</summary>
        internal static bool IsLook(string field) => field.StartsWith("flash", StringComparison.Ordinal);

        private const string InBoth = " (and in Update)";

        // Clocks that an attack looks at in FixedUpdate: tools/PatchCheck/StepClocks.cs finds them in the game and compares. Counted in Update, the beat was missing whenever the
        // attack ended between the two, by a blow in the step of the physics or by a new cast (BeatCount.LooksInStep).
        private static readonly string[] InFixedUpdate =
        {
            "AirBoss/AirBossGaleBlastState: effectStopwatch",
            "FinalBoss/FinalBossAirBossState: effectStopwatch",
            "FinalBoss/FinalBossFireBossState: lerpStopwatchID",
            "FinalBoss/FinalBossSuperLungeState: windupStopwatchID (and in Update)",
            "FinalBoss/FinalBossWaterAttackState: shotStopwatchID",
            "FinalBoss/FinalBossWaterBossState: delayStopwatch",
            "FireBoss/FireBossDragonLineState: lerpStopwatchID",
            "FireBoss/FireBossFireComboState: effectStopwatch",
            "FireBoss/FireBossFireComboState: moveStopwatch",
            "IceBoss/IceBossAquaBeamState: delayStopwatch",
            "IceBoss/IceBossIceSwordState: moveStopwatch",
            "LightningBoss/LightningBossDashState: dashTimer (and in Update)",
            "WindMinion/WindMinionAttackState: delayStopwatch",
            "WindMinion/WindMinionAttackState: windupStopwatchID",
        };

        private static Layout LayoutOf(Type kind)
        {
            if (_layouts.TryGetValue(kind, out var layout)) return layout;
            layout = new Layout();
            var ints = new List<string>();
            var quick = new List<string>();
            // A coffin leaps by its picture, which has no clock, and only its landing shows and hurts (Landed). What the attack notes of its way a copy, which the
            // stream moves, can come to later or never.
            if (kind == typeof(Coffin.CoffinAttackState))
            {
                layout.HasOwnNotes = true;
                return _layouts[kind] = layout;
            }
            const BindingFlags Own = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            for (var type = kind; type != null && type != typeof(object); type = type.BaseType)
            {
                // Not how strong it is and when it may be used again: those two are not about this attack.
                if (type == typeof(Boss.BossUltimateState) || type == typeof(Boss.BossSkillState)) continue;
                bool every = type != typeof(Enemy.SkillState);
                foreach (var field in type.GetFields(Own))
                {
                    if (IsLook(field.Name)) continue;
                    // That an upgraded earth minion's leap is its second one the host's knows from its beginning. The copy, whose states come from the host, notes it only as it lands: one note more than
                    // the host's had, so the blast of that landing went out as if it were too much (helpers-1 2026-12-31_16-01-04, 36.0 s: its burst of stones was missing).
                    if (kind == typeof(EarthMinion.EarthMinionAttackState) && field.Name == "empDoubleUp") continue;
                    // The dust of a rolling blob and its next look for a target go round and round until it touches somebody, and then stand for good. The host's had rolled for a puff longer, the copy
                    // bounced as the word came, and it waited all of 0.3 s for a puff that could not come (playthrough-hard 2026-12-30_14-26-02, 970.4 s). Which others are like that: tools/PatchCheck/Touched.cs.
                    if (kind == typeof(BlobRoller.BlobRollState) && (field.Name == "dustTimer" || field.Name == "targetStopwatch")) continue;
                    // Whom it touches on its way stops this clock, and that is not in the same moment on every screen: it had run out already on one of them.
                    // That the way is over is a note.
                    if (kind == typeof(ThunderRogue.ThunderRogueTeleStrikeState) && field.Name == "moveStopwatchID") continue;
                    else if (field.FieldType == typeof(int) && (field.Name.EndsWith("StopwatchID", StringComparison.Ordinal) || field.Name.EndsWith("TimerID", StringComparison.Ordinal)))
                    {
                        layout.Clocks.Add(AccessTools.FieldRefAccess<int>(type, field.Name));
                        ints.Add(field.Name);
                    }
                    else if (field.FieldType == typeof(ChaosQuickStopwatch))
                    {
                        layout.Quick.Add(AccessTools.FieldRefAccess<ChaosQuickStopwatch>(type, field.Name));
                        quick.Add(field.Name);
                    }
                    else if (field.FieldType == typeof(bool) && (every || field.Name == "windupComplete" || field.Name == "exitQueued"))
                    {
                        var note = AccessTools.FieldRefAccess<bool>(type, field.Name);
                        layout.Notes.Add(attack => note(attack));
                        layout.HasOwnNotes |= every;
                    }
                }
                if (!every) break;
            }
            ints.AddRange(quick);
            string name = kind.FullName.Replace('+', '/') + ": ";
            for (int i = 0; i < ints.Count; i++)
            {
                bool both = Array.IndexOf(InFixedUpdate, name + ints[i] + InBoth) >= 0;
                if (both || Array.IndexOf(InFixedUpdate, name + ints[i]) >= 0) layout.InStep.Add(new KeyValuePair<int, bool>(i, both));
            }
            if (kind == typeof(Cyclops.CyclopsAttackState)) layout.Notes.Add(attack => EnemyStateSync.BeamIsOut((Cyclops.CyclopsAttackState)attack));
            if (kind == typeof(FrostZoneEnemy.FrostZoneAttackState)) layout.Notes.Add(attack => HaveSwung((FrostZoneEnemy.FrostZoneAttackState)attack));
            if (kind == typeof(FinalBoss.FinalBossChaosGrabState))
                for (int i = 0; i < MostCoils; i++)
                {
                    int number = i;
                    layout.Notes.Add(attack => HasStruck((FinalBoss.FinalBossChaosGrabState)attack, number));
                }
            return _layouts[kind] = layout;
        }

        private int ClockCount => _layout.Clocks.Count + _layout.Quick.Count;

        private int IdOf(int clock) =>
            clock < _layout.Clocks.Count ? _layout.Clocks[clock](_attack!)
            : _layout.Quick[clock - _layout.Clocks.Count](_attack!) is ChaosQuickStopwatch quick ? quick.ID : 0;

        /// <summary>The boss or enemy goes over to this state, whose OnEnter has not run yet.</summary>
        internal static void Enters(EnemyNetId boss, IState? next)
        {
            if (CountsForDeath(next)) (boss.Beats ??= new AttackBeats()).Begin(next!, boss.Entity.health);
            else boss.Beats?.End();
            if (HasOwnSteps(next)) (boss.LastBlow ??= new BeatCount(0, 0)).Begin();
            if (boss.Deadly == null) return;
            if (boss.Beats?._attack != null) boss.Beats._count.KnowsOf(boss.Deadly);
            if (HasOwnSteps(next)) boss.LastBlow!.KnowsOf(boss.Deadly);
        }

        /// <summary>Guest: the host has said the number of the blow that kills this one, or that it has no health left, and not yet how far its volley or leap was. The copy
        /// begins nothing new until then: a mage no fireball, an archer no shot, a lancer no jump and no strike.</summary>
        internal static bool AwaitsDeath(EnemyNetId copy, IState? state) =>
            !NetManager.IsHost && HasOwnSteps(state) && copy.LastBlow != null && copy.Entity.health != null
            && (copy.LastBlow.WaitsForDeath(copy.Entity.health.CurrentHealthValue, Time.unscaledTime)
                || copy.LastBlow.IsOpen && EnemyStateSync.HostsSteps(copy.Entity.fsm) == 0 && News.Waits(Time.realtimeSinceStartup));

        /// <summary>Guest: a deadly blow may lie among what this game has not read yet.</summary>
        internal static readonly UnreadNews News = new UnreadNews();

        /// <summary>Guest: the death is here, and the host's came to the end of the attack that still runs here.</summary>
        internal static void KnowsItsEnd(EnemyNetId copy)
        {
            copy.LastBlow?.DeathIsHere();
            copy.Beats?._count.DeathIsHere();
        }

        internal bool IsOf(IState state) => ReferenceEquals(state, _attack);

        private void End()
        {
            _attack = null;
            _doneAt = _overAt = null;
            _toKnow = 0;
            _landed = false;
            _blastBefore = null;
            _health = null;
            _shots.Clear();
        }

        private void Begin(IState attack, Health? health)
        {
            End();
            var layout = LayoutOf(attack.GetType());
            if (!ReferenceEquals(layout, _layout))
            {
                _layout = layout;
                _count = new BeatCount(ClockCount, layout.Notes.Count + 1);
                foreach (var clock in layout.InStep) _count.LooksInStep(clock.Key, clock.Value);
            }
            _attack = attack;
            _health = health;
            if (attack is EarthMinion.EarthMinionAttackState leap) _blastBefore = Blast(leap);
            _count.Begin();
            _seen = 0;
            SteppedAt = Time.time;
            for (int i = 0; i < ClockCount; i++) _count.Old(i, IdOf(i));
        }

        private void Look(bool noted, bool inStep = false)
        {
            for (int i = 0; i < ClockCount; i++)
            {
                int id = IdOf(i);
                _count.See(i, id, !ChaosStopwatch.Check(id), ChaosStopwatch.GetRemainingIntervals(id), noted, inStep);
            }
            for (int i = 0; i < _layout.Notes.Count; i++) _count.Note(i, _layout.Notes[i](_attack!));
            if (_attack is EarthMinion.EarthMinionAttackState leap && !Leapt(leap)) _blastBefore = Blast(leap);
            _count.Note(_layout.Notes.Count, _landed || HasBlasted());
            _count.NotesSeen();
            if (_count.Beats + _count.Changes == _seen) return;
            _seen = _count.Beats + _count.Changes;
            SteppedAt = Time.time;
        }

        // An upgraded earth minion leaps twice, and as the second leap begins the blast of the first landing is still there. Counted as this leap's, neither screen noted the second landing:
        // the host's minion ended 75 ms after it, and the copy, 95 ms behind, went without having struck (spells-earth 2026-12-31_11-52-24, 151.1 s).
        // The copy can even come down from its first leap in the second attack: the host's word began that while the copy was still in the air, and it landed 25 ms later (helpers-1 2026-12-31_18-40-15,
        // 173.2 s). So a blast counts only if it came after the leap of this very attack (Look).
        private bool HasBlasted() => _attack is EarthMinion.EarthMinionAttackState leap && Blast(leap) is EarthExplosion blast && blast != null && !ReferenceEquals(blast, _blastBefore);

        private bool Due()
        {
            for (int i = 0; i < ClockCount; i++)
            {
                int id = IdOf(i);
                if (_count.IsDue(i, !ChaosStopwatch.Check(id), ChaosStopwatch.GetRemainingCharges(id))) return true;
            }
            return false;
        }

        // Seconds until this clock brings a beat. Null: it is paused.
        private float? LeftOf(int clock)
        {
            if (!ChaosStopwatch.entries.TryGetValue(IdOf(clock), out var its)) return 0f;
            if (its.paused) return null;
            return its.useInterval && its.charges > 0 ? 0f : Mathf.Max(0f, its.endTime - StandingThings.Now());
        }

        /// <summary>Guest, as the game's time all but stands: the clock that the copy's attack waits for next has run out, and as much time is over for its others (EnemyStateSync.ComesAtOnce).</summary>
        /// <param name="again">The last run brought nothing.</param>
        /// <param name="inStep">The attack looks at it in FixedUpdate.</param>
        internal static bool MakeDue(EnemyNetId copy, bool again, out bool inStep)
        {
            inStep = false;
            if (!(copy.Beats is AttackBeats beats) || beats._attack == null) return false;
            beats.Look(noted: false);
            int next = beats._count.Next(beats.LeftOf, again);
            if (next < 0) return false;
            inStep = beats._count.OnlyInStep(next);
            float passes = beats.LeftOf(next) ?? 0f;
            for (int i = 0; i < beats.ClockCount; i++)
                if (i != next && beats.LeftOf(i) != null) ChaosStopwatch.ReduceTimeRemaining(beats.IdOf(i), passes);
            int id = beats.IdOf(next);
            if (!ChaosStopwatch.entries.TryGetValue(id, out var clock) || clock.useInterval && clock.charges > 0) return true;
            ChaosStopwatch.ReduceTimeRemaining(id, passes);
            if (clock.useInterval && clock.intervalsRemaining > 0) clock.endTime += clock.intervalTime; // as the game does it: the one after it comes a whole interval later
            else ChaosStopwatch.Stop(id); // all of its intervals are used up: gone with the next look of the game
            MageVolley.RunsOut(id);
            return true;
        }

#if DEBUG
        internal static bool HeldForWord; // for last-shots: a part was due between a blow and the word of what it stopped
#endif

        /// <summary>Right before the state runs. One that has run out counts from where the attack looks at it: in Update, or in FixedUpdate (InFixedUpdate).</summary>
        /// <returns>False: the attack of the host's boss, which is dead, never came to what would happen now.</returns>
        internal bool Runs(IState state, bool fixedStep)
        {
            if (!ReferenceEquals(state, _attack)) return true;
            Look(noted: false);
            if (!_count.MayGoOn(_count.Limit != int.MaxValue && Due())) return false;
            if (!NetManager.IsHost && _health != null && (_count.WaitsForDeath(_health.CurrentHealthValue, Time.unscaledTime) || MayBeDead) && Due()) return false;
            if (!NetManager.IsHost && _health != null && _count.WaitsForWord(_health.CurrentHealthValue, Time.unscaledTime) && Due())
            {
#if DEBUG
                HeldForWord = true;
#endif
                return false;
            }
            Look(noted: true, inStep: fixedStep);
            return true;
        }

        /// <summary>Guest: the host's number of a blow at this enemy, which may be its last.</summary>
        internal static void WasHit(EnemyNetId copy, Health health, int damage)
        {
            bool isOwn = ReferenceEquals(health, copy.Entity.health);
            if (isOwn && copy.Blows.Number(damage, Time.unscaledTime) && health.CurrentHealthValue > 0) return; // what it brought was here before it: nothing to wait for
            copy.Beats?.WasHit(health, damage);
            if (isOwn && damage >= health.CurrentHealthValue)
            {
                copy.Deadly ??= new BeatCount(0, 0);
                copy.Deadly.Doomed(damage, health.CurrentHealthValue, Time.unscaledTime);
            }
            if (isOwn && HasOwnSteps(copy.Entity.fsm?.currentState)) copy.LastBlow?.Doomed(damage, health.CurrentHealthValue, Time.unscaledTime);
        }

        private void WasHit(Health health, int damage)
        {
            if (_attack == null || !ReferenceEquals(health, _health)) return;
            _count.Doomed(damage, health.CurrentHealthValue, Time.unscaledTime);
#if DEBUG
            EnemyStateSync.WordIsLate();
#endif
            // Hardly any blow stops a boss, and he is hit all the time.
            if (!(_attack is Boss.BossSkillState)) _count.Struck(damage, health.CurrentHealthValue, Time.unscaledTime);
        }

        /// <summary>Guest: the same for what an attack makes without a clock, in its second frame: Runs asks the clocks only (LaserOrbs).</summary>
        internal bool MayBeDead => _count.IsOpen && News.Waits(Time.realtimeSinceStartup);

        internal bool WaitsForDeath(IState state) =>
            !NetManager.IsHost && ReferenceEquals(state, _attack) && _health != null && _count.WaitsForDeath(_health.CurrentHealthValue, Time.unscaledTime);

        /// <summary>Guest: the state that the blow brought is here, and says that something had come off. One at a shield takes no health, so the health does not tell that.</summary>
        internal void WordIsHere() => _count.WordIsHere();

        /// <summary>Guest: what the host's attack had done as it ended is still missing here, and no beat says so.</summary>
        internal void GoOn() => _count.Limit = int.MaxValue;

        /// <summary>Host: the same for its own bosses and enemies, whose states the game runs.</summary>
        internal static void HostRuns(Entity entity, bool fixedStep)
        {
            if (!NetManager.IsHost || entity.fsm == null || !CountsForDeath(entity.fsm.currentState) || !string.IsNullOrEmpty(entity.fsm.queuedState)) return;
            if (EnemyStateSync.IdOf(entity.fsm)?.Beats is AttackBeats beats) beats.Runs(entity.fsm.currentState, fixedStep);
        }

        /// <summary>A zone enemy or a minion that is hit before anything has come off: its copy is hit at once and waits for nothing.</summary>
        internal static bool NothingYet(IState? state, int steps, int notes) => (state is ZoneEnemy.ZoneAttackState || IsMinions(state)) && steps <= 1 && notes == 0;

        /// <summary>For the messages: 1 and the beats of the attack that runs, 0 = not known.</summary>
        internal static byte StepsOf(EnemyNetId boss, IState? state, out byte notes)
        {
            notes = 0;
            if (!(boss.Beats is AttackBeats beats) || state == null || !ReferenceEquals(state, beats._attack)) return 0;
            beats.Look(noted: false);
            notes = (byte)Math.Min(byte.MaxValue, beats._count.Changes);
            return (byte)Math.Min(byte.MaxValue, 1 + beats._count.Beats);
        }

        /// <summary>Guest: the host's boss is dead or was hit. Whether the copy's attack goes on for now.</summary>
        internal static bool ComesFirst(EnemyNetId boss, IState? state, int hostSteps, int hostNotes, float ran, float ranOnHost, float frame, float waited, bool falls)
        {
            int steps = StepsOf(boss, state, out byte notes);
            if (steps == 0) return LateAttack.ComesFirst(ran, ranOnHost, frame, waited); // it was in it when this guest came
            // The laser fires a cyclops's beam by itself, so no beat holds it back. The host's died a moment before that, and the copy, which went on for as long as the
            // host's had, fired 80 ms after its health was gone (playthrough 2026-12-29_05-40-33, 99.8 s). In that attack nothing else is noted before the beam.
            if (state is Cyclops.CyclopsAttackState && hostNotes == 0) return false;
            var beats = boss.Beats!;
            beats._count.DeathIsHere();
            beats._count.Limit = hostSteps == byte.MaxValue ? int.MaxValue : hostSteps - 1;
            // The coils come several clocks after the last beat, and each of those can be a frame late here. So they are waited for like a part.
            if (state is FinalBoss.FinalBossChaosGrabState && notes < hostNotes) return beats._count.MayGoOn(beats.Due()) && LateAttack.ComesFirst(notes, hostNotes, waited);
            // A strike that waits for the animation shows only in a note. An enemy's attack without any may last the frame longer.
            bool lacksNote = notes < hostNotes || !Counts(state) && !beats._layout.HasOwnNotes;
            bool lands = notes < hostNotes && (state is Coffin.CoffinAttackState || state is EarthMinion.EarthMinionAttackState
                || IsMinions(state) && MinionStrikes.Awaits(boss.Entity)); // the word and the end can come together
            return beats._count.MayGoOn(beats.Due()) && LateAttack.ComesFirst(steps, hostSteps, lacksNote, ran, ranOnHost, frame, waited, lands, falls);
        }

        /// <summary>Guest: the attack that runs has made or launched this projectile. Also one that names no owner, and one of a boss's pool.</summary>
        /// <param name="goesByNote">No clock tells that the attack came that far, only a note.</param>
        internal void Made(Component shot, string skill = "", bool goesByNote = false)
        {
            if (_attack == null) return;
            Look(noted: false);
            for (int i = _shots.Count - 1; i >= 0; i--)
                if (ReferenceEquals(_shots[i].It, shot))
                {
                    if (_shots[i].Beat == _count.Beats) return; // made, and now announced
                    _shots.RemoveAt(i);
                }
            _shots.Add(new Shot { It = shot, Beat = _count.Beats, Skill = skill, At = Time.unscaledTime, Notes = goesByNote ? _count.Changes : 0 });
            _toKnow++;
        }

        /// <summary>A coffin comes down. On every screen, before what that shows is noted.</summary>
        internal void Landed()
        {
            if (_attack is Coffin.CoffinAttackState) _landed = true;
        }

        /// <summary>Guest: an update of the attack is over. What came with its strikes goes out with the first of them.</summary>
        internal void Updated(List<EnemyStrikes.Echo> echoes)
        {
            if (_attack == null) return;
            var skill = _attack as Enemy.SkillState;
            bool done = skill != null && skill.windupComplete, over = done || skill != null && ChaosStopwatch.Check(skill.windupStopwatchID);
            if (done) _doneAt ??= Time.unscaledTime;
            if (over) _overAt ??= Time.unscaledTime;
            if (_toKnow == 0) return;
            _toKnow = 0;
            bool given = echoes.Count == 0;
            for (int i = 0; i < _shots.Count; i++)
            {
                var one = _shots[i];
                if (one.Known) continue;
                one.Known = true;
                one.Done = done;
                one.Over = over;
                if (!given && !(one.It is Projectile))
                {
                    one.Echoes = new List<EnemyStrikes.Echo>(echoes);
                    given = true;
                }
                _shots[i] = one;
            }
        }

        /// <summary>Guest: this strike has shown more in its own first frame. Nothing if it is no strike of the present attack.</summary>
        internal void CameWith(Component strike, List<EnemyStrikes.Echo> echoes)
        {
            int i = echoes.Count == 0 ? -1 : _shots.FindIndex(one => one.It != null && one.It.gameObject == strike.gameObject);
            if (i < 0) return;
            var its = _shots[i];
            (its.Echoes ??= new List<EnemyStrikes.Echo>()).AddRange(echoes);
            _shots[i] = its;
        }

        /// <summary>Guest: what it made after the last beat of the host's attack goes out.</summary>
        /// <param name="onlyStrikes">Its shots are counted one by one (EnemyStateSync.TakeBackShots).</param>
        internal static void TakeBack(EnemyNetId boss, int hostSteps, int hostNotes, bool onlyStrikes = false)
        {
            if (!(boss.Beats is AttackBeats beats) || hostSteps == byte.MaxValue) return;
            foreach (var one in beats._shots)
            {
                if (!LateAttack.IsTooMuch(one.Beat, one.Notes, hostSteps, hostNotes) || one.It == null || !one.It.gameObject.activeInHierarchy) continue;
                if (one.It is Projectile shot)
                {
                    if (onlyStrikes) continue;
                    if (SyncRecorder.On) SyncRecorder.ProjectileTakenBack(shot, boss.Entity);
                    ShotTakeBack.GoOut(shot);
                }
                else if (onlyStrikes && !LateAttack.CanBeNews(Time.unscaledTime - one.At)) continue;
                else GoesOut(one);
                ThrottledLog.Info("boss-ahead", $"[EnemySync] A shot or strike of {boss.Entity.name} goes out, the host's attack was over before it came that far");
            }
            beats._shots.Clear();
        }

        private static void GoesOut(Shot strike)
        {
            float shownFor = Time.unscaledTime - strike.At;
            EnemyStrikes.GoOut(strike.It, strike.Skill, shownFor);
            if (strike.Echoes != null) EnemyStrikes.GoOut(strike.Echoes);
        }

        /// <summary>
        /// Guest: an ordinary enemy's attack was over on the host before its wind-up was, and the copy's has just gone on. What it struck
        /// with then goes out, and the end of the attack does what it does after a wind-up that was cut short: an earth mage's wave, there from the
        /// beginning, never starts.
        /// </summary>
        /// <param name="died">A death tells whether the clock of the wind-up had run out, a blow only whether the wind-up was complete. A thunder mage's is not
        /// before the last of its blasts, so a blow cannot say that there was none, and they stay.</param>
        internal static void TakeBackAll(EnemyNetId enemy, bool died)
        {
            if (!(enemy.Beats is AttackBeats beats) || !(beats._attack is Enemy.SkillState skill) || skill is Boss.BossSkillState
                || !((died ? beats._overAt : beats._doneAt) is float since) || !LateAttack.CanBeNews(Time.unscaledTime - since)) return;
            int gone = 0;
            foreach (var one in beats._shots)
                if ((died ? one.Over : one.Done) && !(one.It is Projectile) && one.It != null && one.It.gameObject.activeInHierarchy)
                {
                    GoesOut(one);
                    gone++;
                }
            beats._shots.Clear();
            EnemyStrikes.EndShield(enemy.Entity, skill);
            skill.windupComplete = false;
            ThrottledLog.Info("strike-ahead", $"[EnemySync] What {enemy.Entity.name} struck with goes out ({gone}), the host's was stopped in its wind-up");
        }
    }
}
