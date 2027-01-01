using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Rocks, ice and fire that come up one after another: such a wave ends where it hits somebody (the rocks of an earth mage, of
    // the earth boss and of Grasping Earth), where a shield or a fire takes it away (NegateWaves: Aqua Bubble, Babylon Scales, Mind Control Cloud,
    // Circle Burner, the fire traps), and where it meets a stronger wave. Every screen decided each of these by its own touch, so a wave ended on one
    // and ran on through the wizard or the shield on the other. Read in the game's code, not seen in a run.
    // Now the host says which wave ended, how, where and at which of its steps. A guest's does nothing by itself, only the rocks of the own Grasping Earth
    // stop at once at whom they hit, as its player expects; if the host's hit nobody, they stay stopped on that screen, as the spark of such a hit stays.
    // Each wave has a number (WaveNumbers) from what makes it: an attack, an ice seeker, or the fire that a flame archer throws.
    // The walls of fire traps and the pressure waves of a relic need none: they ignore all this. WaveWays goes by these numbers too. tools/PatchCheck/Waves.cs knows every maker of the game.
    // A blow that ends a wizard's Fire Dash or Earth Dash stops its wave too. The copy had come up a few pieces further by then, on the screen
    // of the wizard's own player by the whole way to the host and back. So the host says how far that wave came as well.
    [ModFeature]
    internal static class WavesMeet
    {
        private const float WaitSec = 1f; // the word can be here before the guest's wave is, or has come so far

        // What makes waves that can end so. The others of the game ignore each other and all shields, and stop at nobody. Other waves lose to
        // walls of fire and Churning Earth, and only to those: the game does not find the wave of a part that goes at its head.
        private static readonly string[] Makers =
        {
            "EarthMage+EarthMageEarthWaveState: CreateWave",
            "EarthRogue+EarthRogueEarthDashState: PlayDashEffects",
            "EarthBoss+EarthBossLeapAttackState: CreateEarthWaves",
            "EarthArcher+EarthArcherVineWaveState: ExecuteSkill",
            "EarthZoneEnemy+EarthZoneAttackState: CreateEarthWave",
            "FlameArcher+FlameArcherThrowFlameState: ExecuteSkill", // throws what makes the next
            "ThrownFireTrail: CreateTrail",
            "FlameKnight+FlameKnightFireWallState: CreateFireWall",
            "FlameRogue+FlameRogueFlameRushState: PlayDashEffects",
            "Boss: CreateFireTrail", // the fire boss
            "IceSeeker: CreateIceWave",
            "FlameKnight+FlameKnightCombustionWaveState: CreateCombustionWave",
            "FireBoss+FireBossHeelDropState: CreateCombustionWave",
            "FrostLancer+FrostLancerIceWaveState: OnLanding",
            "IceBoss+IceBossIceDashState: CreateIceWave",
            "AirBoss+AirBossPressureWaveState: CreatePressureWave", // ignores all this, but it steers (WaveWays)
            "FinalBoss+FinalBossEarthAttackState: CreateDragonStomp",
            "Player+EarthDashState: OnEnter",
            "Player+FireDashState: OnEnter",
            "Player+SummonFireWall: CreateFireWall",
            "Player+UseFlameLeap: CreateFireWall",
            "Player+SummonChurningEarth: ExecuteSkill",
            "Player+FlameCrossBasic: CreateFireCross",
            "Player+SummonIceWaveState: CreateIceWave",
            "Player+UseVortexWave: ExecuteSkill", // ignores all this, but it leaves out pieces (WaveGaps)
            "Player+UseCombustionWave: ExecuteSkill",
            "Player+UseGraspingEarth: CreateGraspingWave",
            "Player+UseSpikeRing: CreateSpikeRing",
            "Player+UseVineWave: CreateVineWave",
            "Player+UseDragonStomp: CreateDragonStomp",
            "Player+UseDragonGrade: CreateDive",
        };

        private sealed class Known
        {
            public Wave It = null!;
            public int Number;
            public bool Own;
            public bool Wizards; // made by an arcana, or the way back of such a wave
        }

        private static readonly List<Known> _known = new List<Known>();
        private static readonly WaveNumbers _numbers = new WaveNumbers();
        private static readonly EarlyNews<ShotMet> _waiting = new EarlyNews<ShotMet>(WaitSec, 64);
        private static readonly List<KeyValuePair<ThrownFireTrail, int>> _thrown = new List<KeyValuePair<ThrownFireTrail, int>>(); // and by which attack
        private static object? _maker; // the attack, or the wave of ice, that makes waves right now
        private static bool _applying;

        private static readonly AccessTools.FieldRef<Wave, int> Step = AccessTools.FieldRefAccess<Wave, int>("wavesElapsed");
        private static readonly AccessTools.FieldRef<Wave, int> Damage = AccessTools.FieldRefAccess<Wave, int>("calculatedDamage");
        private static readonly AccessTools.FieldRef<Wave, Vector2> Last = AccessTools.FieldRefAccess<Wave, Vector2>("lastWavePosition");
        private static readonly AccessTools.FieldRef<EarthWave, bool> Struck = AccessTools.FieldRefAccess<EarthWave, bool>("stopped");
        private static readonly AccessTools.FieldRef<Player.FireDashState, FireWall> OfFireDash = AccessTools.FieldRefAccess<Player.FireDashState, FireWall>("currentFW");
        private static readonly AccessTools.FieldRef<Player.EarthDashState, EarthWave> OfEarthDash = AccessTools.FieldRefAccess<Player.EarthDashState, EarthWave>("currentEW");
        private static readonly MethodInfo Hits = AccessTools.DeclaredMethod(typeof(Wave), "HandleCollision");
        private static readonly MethodInfo LosesDamage = AccessTools.DeclaredMethod(typeof(Wave), "ApplyDamageOverride");
        private static readonly Dictionary<Type, FieldInfo> _fsms = new Dictionary<Type, FieldInfo>();
        private static FieldInfo? _returns; // the wave of ice whose coroutine this is

#if DEBUG
        /// <summary>For the test: on this screen no wave ends by a touch of its own.</summary>
        internal static bool Blind = false;
        internal static void Give(Wave wave, int number, bool wizards = false) => _known.Add(new Known { It = wave, Number = number, Wizards = wizards });
#endif

        private static bool IsGuest => NetManager.IsConnected && !NetManager.IsHost;

        private static void Init(BepInEx.Configuration.ConfigFile cfg) => Pump.Add(651, "waves that end", Tick); // the news is delivered at 650

        private static IEnumerable<Action> PatchParts(Harmony h)
        {
            GoneThings.Sweep(_known, wave => wave.It == null);
            GoneThings.Sweep(_thrown, trail => trail.Key == null);
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(WavesMeet), name);
            foreach (string line in Makers)
            {
                int colon = line.IndexOf(':');
                string type = line.Substring(0, colon), method = line.Substring(colon + 2);
                yield return () =>
                {
                    var makes = AccessTools.DeclaredMethod(typeof(GameController).Assembly.GetType(type), method) ?? throw new MissingMethodException(type, method);
                    h.Patch(makes, prefix: Own(nameof(Begin)), finalizer: Own(nameof(End)));
                };
            }
            yield return () =>
            {
                h.Patch(AccessTools.DeclaredMethod(typeof(ThrownFireTrail), "Awake"), postfix: Own(nameof(Thrown)));
                foreach (var dash in new[] { typeof(Player.FireDashState), typeof(Player.EarthDashState) })
                    h.Patch(AccessTools.DeclaredMethod(dash, "OnExit"), prefix: Own(nameof(DashEnds)), postfix: Own(nameof(DashHasEnded)));
            };
            yield return () =>
            {
                var steps = AccessTools.Inner(typeof(IceWaveBase), "<CreateReturnWave>c__Iterator0") ?? throw new MissingMethodException("IceWaveBase", "CreateReturnWave");
                _returns = AccessTools.Field(steps, "$this") ?? throw new MissingFieldException("IceWaveBase.CreateReturnWave", "$this");
                h.Patch(AccessTools.DeclaredMethod(steps, "MoveNext"), prefix: Own(nameof(BeginReturn)), finalizer: Own(nameof(End)));
                h.Patch(AccessTools.DeclaredMethod(typeof(Wave), "SetSkillData"), postfix: Own(nameof(Made)));
                h.Patch(Hits, prefix: Own(nameof(MayHit)), postfix: Own(nameof(HasHit)));
                h.Patch(AccessTools.DeclaredMethod(typeof(EarthWave), "HandleCollision"), prefix: Own(nameof(MayHit)), postfix: Own(nameof(HasHit)));
                h.Patch(AccessTools.DeclaredMethod(typeof(NegateWaves), "OnTriggerEnter2D"), prefix: Own(nameof(MayTake)), postfix: Own(nameof(HasTaken)));
                h.Patch(AccessTools.DeclaredMethod(typeof(Wave), "OnWaveCollision"), prefix: Own(nameof(MayMeet)), postfix: Own(nameof(HaveMet)));
            };
        }

        /// <summary>A cast begins under the name of one that never was: its first wave is the first again.</summary>
        internal static void NamedAgain(int slot, CastId cast) => _numbers.Forget(WaveNumbers.OfCast(slot, cast.Skill, cast.Press, cast.Number));

        private static void OnSceneLoaded(string scene) => Clear();
        private static void OnSessionEnd() => Clear();

        private static void Clear()
        {
            _known.Clear();
            _thrown.Clear();
            _fsms.Clear();
            _numbers.Clear();
            _waiting.Clear();
        }

        // -- The number of a wave ----------------------------------------------------------------

        private static void Begin(object __instance, out object? __state)
        {
            __state = _maker;
            _maker = NetManager.IsConnected ? __instance : null;
        }

        private static void BeginReturn(object __instance, out object? __state)
        {
            __state = _maker;
            _maker = NetManager.IsConnected ? _returns!.GetValue(__instance) : null;
        }

        private static void End(object? __state) => _maker = __state;

        private static void Made(Wave __instance)
        {
            if (_maker == null || !NetManager.IsConnected) return;
            bool byWizard = _maker is Player.SkillState || _maker is IceWaveBase before && IsWizards(before);
            _known.RemoveAll(one => one.It == null || ReferenceEquals(one.It, __instance));
            if (AttackOf(_maker, out bool own) is int attack)
                _known.Add(new Known { It = __instance, Number = _numbers.Next(attack, Time.time), Own = own, Wizards = byWizard });
        }

        // The fire that a flame archer throws burns two ways where it lands, whatever the archer does by then.
        private static void Thrown(ThrownFireTrail __instance)
        {
            if (_maker == null) return;
            _thrown.RemoveAll(one => one.Key == null);
            if (AttackOf(_maker, out _) is int attack) _thrown.Add(new KeyValuePair<ThrownFireTrail, int>(__instance, attack));
        }

        private static int? AttackOf(object maker, out bool own)
        {
            own = false;
            if (maker is ThrownFireTrail fire)
            {
                int at = _thrown.FindIndex(one => ReferenceEquals(one.Key, fire));
                return at < 0 ? (int?)null : _thrown[at].Value;
            }
            // By itself, not by its state: it goes off at the host's word, which can be here before that of its last state.
            if (maker is IceSeeker seeker)
                return seeker.fsm != null && EnemyStateSync.IdOf(seeker.fsm) is EnemyNetId netId ? WaveNumbers.OfSeeker(netId.Id) : (int?)null;
            if (maker is IceWaveBase before)
            {
                var known = Of(before);
                own = known?.Own ?? false;
                return known == null ? (int?)null : WaveNumbers.Returning(known.Number);
            }
            if (maker is Player.SkillState cast)
            {
                int skill = cast.parent == null ? -1 : Array.IndexOf(cast.parent.assignedSkills, cast);
                if (skill < 0) return null;
                own = cast.parent!.playerID == NetManager.OwnSlot;
                var id = AttackDice.LastCast(cast.parent.playerID, skill);
                return WaveNumbers.OfCast(cast.parent.playerID, skill, id.Press, id.Number);
            }
            var type = maker.GetType();
            if (!_fsms.TryGetValue(type, out var field)) _fsms[type] = field = AccessTools.Field(type, "fsm");
            return field?.GetValue(maker) is FSM fsm && EnemyStateSync.StateNumber(fsm, out int enemy, out byte state) ? WaveNumbers.OfState(enemy, state) : (int?)null;
        }

        /// <summary>Guest: this wave of a cast came up late (InReach). It is the nth of it, whatever came up before.</summary>
        internal static void Renumber(Wave wave, Player.SkillState cast, int nth)
        {
            if (AttackOf(cast, out _) is int attack && Of(wave) is Known known) known.Number = WaveNumbers.Nth(attack, nth);
        }

        /// <summary>The number of this wave, the same on every screen, or 0.</summary>
        internal static int Number(Wave wave) => Of(wave)?.Number ?? 0;

        internal static bool IsWizards(Wave wave) => Of(wave) is Known known && known.Wizards;

        private static Known? Of(Wave? wave)
        {
            if (wave is null) return null;
            foreach (var one in _known)
                if (ReferenceEquals(one.It, wave)) return one;
            return null;
        }

        private static bool HasStruck(Wave wave) => wave is EarthWave rocks ? Struck(rocks) : !wave.IsSpawning;

        // -- It hits somebody --------------------------------------------------------------------

        // __state: the host's, and it had not hit anybody. A guest leaves it to the host, but for the own wizard's.
        // The rocks of an Earth Dash run on when they hit somebody, and only burst there, once. Each screen may see that by itself, but not at one who may evade: every screen
        // rolled that for itself, and the guests' burst at a wizard that had evaded on the host (moments-random-versus 2026-12-30_20-41-03, 317.4 s). So there the host's word counts.
        private static bool MayHit(Wave __instance, Collider2D __0, out bool __state)
        {
            __state = false;
            if (!NetManager.IsConnected || _applying || !__instance.stopWaveOnHit && !(__instance is EarthWave) || !(Of(__instance) is Known known)) return true;
            if (!__instance.stopWaveOnHit)
            {
                if (IsGuest) return !MayEvadeRocks(__0);
                __state = !HasStruck(__instance);
                return true;
            }
#if DEBUG
            if (Blind) return false;
#endif
            if (!NetManager.IsHost) return known.Own;
            __state = !HasStruck(__instance);
            return true;
        }

        // Attack.ExecuteAttack looks for it like this. A crit that is evaded has touched all the same.
        private static bool MayEvadeRocks(Collider2D? touched)
        {
            if (touched == null) return false;
            var target = touched.GetComponent<Health>();
            if (target == null && touched.transform.parent != null) target = touched.transform.parent.GetComponent<Health>();
            return target != null && target.evadeStat.CurrentValue > 0f;
        }

        private static void HasHit(Wave __instance, bool __state)
        {
            if (__state && HasStruck(__instance)) Tell(ShotMetKind.WaveHits, __instance);
        }

        // -- A shield takes it away --------------------------------------------------------------

        private static bool MayTake(Collider2D __0, out Wave? __state)
        {
            __state = null;
            if (!NetManager.IsConnected || __0 == null) return true;
            var touched = __0.GetComponent<WaveCollisionDetector>();
            var wave = touched == null ? null : touched.parentWave;
            if (wave == null || Of(wave) == null) return true;
#if DEBUG
            if (Blind) return false;
#endif
            if (IsGuest) return false;
            if (wave.IsSpawning) __state = wave;
            return true;
        }

        private static void HasTaken(Wave? __state)
        {
            if (__state is Wave wave && !wave.IsSpawning) Tell(ShotMetKind.WaveTaken, wave);
        }

        // -- Two waves ---------------------------------------------------------------------------

        private struct Pair
        {
            public Wave? One, Other; // host: those that still run or burn
        }

        // A wall of fire that has come up whole burns on, and a stronger wave still puts it out.
        private static bool CanLose(Wave wave) => wave.IsSpawning || wave.persistentWaves && wave.loseDamageOnCollisions && Damage(wave) > 0;

        private static bool MayMeet(Wave __instance, Collider2D __0, out Pair __state)
        {
            __state = default(Pair);
            if (!NetManager.IsConnected || __0 == null || __0.transform.parent == null || __0.transform.parent.parent == null) return true;
            var other = __0.transform.parent.parent.GetComponent<Wave>(); // as the game looks for it
            if (other == null || ReferenceEquals(other, __instance) || Of(__instance) == null || Of(other) == null) return true;
#if DEBUG
            if (Blind) return false;
#endif
            if (IsGuest) return false;
            if (CanLose(__instance)) __state.One = __instance;
            if (CanLose(other)) __state.Other = other;
            return true;
        }

        // The stronger one runs on. If it has hit somebody by this, that is told in HasHit.
        private static void HaveMet(Pair __state)
        {
            if (HasLost(__state.One)) Tell(ShotMetKind.WaveLoses, __state.One!);
            if (HasLost(__state.Other)) Tell(ShotMetKind.WaveLoses, __state.Other!);
        }

        private static bool HasLost(Wave? wave) => wave is object && !wave.IsSpawning && Damage(wave) <= 0;

        // -- A blow ends the dash that makes it --------------------------------------------------

        private static void DashEnds(object __instance, out Wave? __state)
        {
            __state = null;
            if (!NetManager.IsConnected || !NetManager.IsHost) return;
            Wave? wave = __instance is Player.FireDashState fire ? OfFireDash(fire) : (Wave?)OfEarthDash((Player.EarthDashState)__instance);
            if (wave == null || !wave.IsSpawning) return;
            string? next = ((Player.SkillState)__instance).parent.fsm.nextState?.name;
            // Every end of a plain Earth Dash stops its rocks. That one each screen sees by itself.
            if (next != null && (next.Contains("Hurt") || next == "Dead")) __state = wave;
        }

        private static void DashHasEnded(Wave? __state)
        {
            if (__state is Wave wave && !wave.IsSpawning) Tell(ShotMetKind.WaveStops, wave);
        }

        // -- The host's word ---------------------------------------------------------------------

        private static void Tell(ShotMetKind kind, Wave wave)
        {
            if (!(Of(wave) is Known known)) return;
            var at = Last(wave);
            NetManager.SendMsg(MsgType.ShotMet, ShotMetWire.Write(new ShotMet
            {
                Kind = kind, Flight = known.Number, X = at.x, Y = at.y, Step = WireFit.Byte("piece of a wave", Step(wave))
            }));
        }

        /// <summary>Guest: from ShotsMeet, whose message it is.</summary>
        internal static void Hear(ShotMet word) => _waiting.Add(word, Time.time);

        private static void Tick()
        {
            if (!IsGuest || _waiting.Count == 0) return;
            _waiting.Show(Time.time, word => Show(word, false), word =>
            {
                // It never came so far here, but the host's is over.
                if (!Show(word, true)) ThrottledLog.Info("waves-meet", $"[WavesMeet] {word.Kind} at ({word.X:F1}, {word.Y:F1}): no such wave here");
            });
        }

        private static bool Show(ShotMet word, bool now)
        {
            var known = _known.Find(one => one.Number == word.Flight);
            if (known == null) return false;
            var wave = known.It;
            if (wave == null || !wave.gameObject.activeInHierarchy) return true;
            bool hits = word.Kind == ShotMetKind.WaveHits;
            if (hits && HasStruck(wave)) return true;
            if (!now && wave.IsSpawning && Step(wave) < word.Step) return false;
            ThrottledLog.Info("waves-meet", $"[WavesMeet] {wave.name} {word.Kind} at ({word.X:F1}, {word.Y:F1}), step {word.Step}, as on the host; was at step {Step(wave)}", burst: 5);
#if DEBUG
            AutoTest.CoverageProbe.Hit("feature.WavesMeet");
#endif
            _applying = true;
            try
            {
                if (word.Kind == ShotMetKind.WaveStops)
                {
                    if (wave.IsSpawning) wave.StopWave(true);
                }
                else if (hits) Hits.Invoke(wave, new object?[] { null });
                else if (word.Kind == ShotMetKind.WaveTaken)
                {
                    if (wave.IsSpawning) wave.OnNegate();
                }
                else if (Damage(wave) > 0) LosesDamage.Invoke(wave, new object[] { 0 });
            }
            finally { _applying = false; }
            if (!hits || wave.stopWaveOnHit) WavePieces.HideBeyond(wave, word.Step); // what came up here after the host's was over
            if (hits || word.Kind == ShotMetKind.WaveStops) return true;
            var at = new Vector3(word.X, word.Y, 0f);
            PoolManager.GetPoolItem<HitSparkEmitter>().EmitSingle((HitSparkType)2, at, at, null, null, 0f);
            if (word.Kind != ShotMetKind.WaveTaken) return true;
            CameraController.ShakeCamera(0.25f, false);
            SoundManager.PlayAudioWithDistance("ImpactNegate", (Vector2)at, null, 24f, -1f, 1f, false);
            return true;
        }
    }
}
