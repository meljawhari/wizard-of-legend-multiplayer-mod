using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;
using Named = WolMultiplayer.Network.MinionPairs<Entity>.Named;

namespace WolMultiplayer
{
    // What fights for a wizard by itself: minions, turrets, seekers, snowmen and the familiars of relics. Every screen
    // created them itself, and each one then moved, chose targets and struck on its own: minions 2 to 6 units apart in
    // both sweeps of 2026-12-27, and some struck twice more here than on the host. Now the host gives each one an id with
    // EntitySpawn, like the minions of an enemy, and the enemy stream drives the guest's copy (EnemyStateSync). Each
    // screen still creates them, so they appear at once.
    [ModFeature]
    internal static class WizardHelpers
    {
        internal const int SummonerBase = 0xFF00; // in EntitySpawn a summoner id from here on is a wizard: this + slot
        internal const string AttackState = "Attack";
        private const string DeadState = "Dead";
        private const float LeastAim = 0.5f;      // how far off the place is that a guest's minion aims at, at least
        private const string AimMark = "HostAim";
        private const float Jump = 4f;            // between two messages: it went to its wizard at once
        private const float EnemysJump = 10f;     // likewise to its summoner, which it does from 14 units away

        private sealed class Kind
        {
            public Func<Entity, bool> Is = null!;
            // Whom its attack goes for. Null: where it is and whom it touches is all there is to it.
            public Func<Entity, TargetInfo?>? Target;
            public Action<Entity, TargetInfo?>? Aim;
            // Guest: one that this screen lacks, as its arcana makes it. Null: a relic does that.
            public Func<Player, Named, Entity?>? Create;
            // Guest: it goes, though it did not lose its health.
            public Action<Entity> End = helper => helper.fsm.ChangeState(DeadState, false);
        }

        private static readonly AccessTools.FieldRef<Player.UseBaseMinion, GameObject> MinionPrefab =
            AccessTools.FieldRefAccess<Player.UseBaseMinion, GameObject>("minionPrefab");
        private static readonly AccessTools.FieldRef<Player.UseBaseMinion, List<BasicMinion>> MinionList = AccessTools.FieldRefAccess<Player.UseBaseMinion, List<BasicMinion>>("minionList");
        private static readonly AccessTools.FieldRef<Player.UseSeekers, GameObject> SeekerPrefab =
            AccessTools.FieldRefAccess<Player.UseSeekers, GameObject>("seekerPrefab");
        private static readonly AccessTools.FieldRef<Turret, TargetInfo?> TurretTarget =
            AccessTools.FieldRefAccess<Turret, TargetInfo?>("closestTargetInfo");
        private static readonly AccessTools.FieldRef<ChaosMinion, Transform> ChaosCore = AccessTools.FieldRefAccess<ChaosMinion, Transform>("coreTrans");
        private static readonly AccessTools.FieldRef<ChargeFamiliar, TargetInfo?> FamiliarTarget =
            AccessTools.FieldRefAccess<ChargeFamiliar, TargetInfo?>("closestTarget");
        private static readonly AccessTools.FieldRef<Snowman, bool> WindsUp = AccessTools.FieldRefAccess<Snowman, bool>("windingUp");
        private static readonly AccessTools.FieldRef<Snowman, int> LifeTime = AccessTools.FieldRefAccess<Snowman, int>("lifeTimeStopwatchID");

        private static readonly Kind[] Kinds =
        {
            new Kind
            {
                Is = e => e is BasicMinion minion && !minion.isEnemy,
                Target = e => ((BasicMinion)e).closestTargetInfo,
                Aim = (e, target) => ((BasicMinion)e).closestTargetInfo = target,
                Create = CreateMinion,
                End = e => ((BasicMinion)e).DestroyMinion(), // some burst
            },
            new Kind
            {
                Is = e => e is Turret turret && !turret.isEnemy,
                Target = e => TurretTarget((Turret)e),
                Aim = (e, target) => TurretTarget((Turret)e) = target,
                Create = CreateTurret,
            },
            new Kind { Is = e => e is Seeker seeker && !seeker.isEnemy, Create = CreateSeeker },
            new Kind
            {
                Is = e => e is ChargeFamiliar,
                Target = e => FamiliarTarget((ChargeFamiliar)e),
                Aim = (e, target) => FamiliarTarget((ChargeFamiliar)e) = target,
            },
            new Kind { Is = e => e is Snowman, Create = CreateSnowman, End = Melt }, // has no states
        };

        private static readonly MinionPairs<Entity> _pairs = new MinionPairs<Entity>();
        // A familiar lives as long as its relic, over all floors, and ids do not. So these are named again and again.
        private static readonly List<ChargeFamiliar> _familiars = new List<ChargeFamiliar>();
        private static readonly Dictionary<string, int> _familiarIds = new Dictionary<string, int>(); // guest
        private static bool _creating;

        /// <summary>A helper is being made by the host's word, as that of an arcana.</summary>
        internal static bool Creating => _creating;

        private static bool IsGuest => NetManager.IsConnected && !NetManager.IsHost;

        private static Kind? KindOf(Entity entity)
        {
            foreach (var kind in Kinds)
                if (kind.Is(entity)) return kind;
            return null;
        }

        internal static bool IsOne(Entity entity) => KindOf(entity) != null;

        /// <summary>EnemyShots counts what it fires. Those two fire in the first step of their attack and nowhere else, on
        /// every screen. The host's can be over in just that step, its time being up, and then it never fired.</summary>
        internal static bool CountsShots(Entity entity) => entity is FireMinion || entity is WaterMinion;

        /// <summary>It names its target to the guests as this state begins.</summary>
        internal static bool Strikes(Entity entity, string state) => state == AttackState && KindOf(entity)?.Target != null;

        /// <summary>It follows its wizard and does nothing else, so half as many messages do.</summary>
        internal static bool IsCalm(Entity entity) => entity is ChargeFamiliar && entity.fsm?.currentState is ChargeFamiliar.FollowState;

        internal static TargetInfo? TargetOf(Entity entity) => KindOf(entity)?.Target?.Invoke(entity);

        private static void Init(BepInEx.Configuration.ConfigFile cfg) => Pump.Add(652, "wizards' helpers", Tick);

        private static void Patch(Harmony h)
        {
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.UseBaseMinion), "SummonMinion"), postfix: Own(nameof(MinionSummoned)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.SummonTurretState), "ExecuteSkill"), postfix: Own(nameof(TurretSummoned)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.UseSeekers), "CreateSeeker"), postfix: Own(nameof(SeekerSummoned)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.SummonSnowman), "ExecuteSkill"), postfix: Own(nameof(SnowmanSummoned)));
            h.Patch(AccessTools.DeclaredMethod(typeof(ChargeFamiliar), "Start"), postfix: Own(nameof(FamiliarStarted)));

            h.Patch(AccessTools.DeclaredMethod(typeof(Turret), "TrackClosestTarget"), prefix: Own(nameof(TrackPrefix)), postfix: Own(nameof(Tracked)));
            h.Patch(AccessTools.DeclaredMethod(typeof(BasicMinion), "HandleTeleportToPlayer"), prefix: Own(nameof(MayTeleport)), postfix: Own(nameof(HasGoneHome)));
            foreach (var type in new[] { typeof(BasicMinion), typeof(FireMinion), typeof(EarthMinion), typeof(WindMinion) })
                h.Patch(AccessTools.DeclaredMethod(type, "DestroyMinion"), prefix: Own(nameof(MayEnd)));
        }

        private static HarmonyMethod Own(string name) => new HarmonyMethod(typeof(WizardHelpers), name);

        private static void OnSessionEnd()
        {
            ResetLevel();
#if DEBUG
            NamedEarlierSec = 0f;
#endif
        }

        /// <summary>The ids of this level are no longer valid.</summary>
        internal static void ResetLevel()
        {
            _pairs.Clear();
            _familiarIds.Clear();
        }

        // -- Every screen: one was created ---------------------------------------------------------

        private static void MinionSummoned(Player.UseBaseMinion __instance, BasicMinion __result)
        {
            if (__result != null) Summoned(__result, __instance, MinionPrefab(__instance).name, __result.startingHealth);
        }

        private static void TurretSummoned(Player.SummonTurretState __instance, Turret ___currentST) =>
            Summoned(___currentST, __instance, nameof(Turret));

        private static void SeekerSummoned(Player.UseSeekers __instance, Seeker ___currentSeeker) =>
            Summoned(___currentSeeker, __instance, SeekerPrefab(__instance).name, ___currentSeeker.startingHealth);

        private static void SnowmanSummoned(Player.SummonSnowman __instance, Snowman ___currentSM) =>
            Summoned(___currentSM, __instance, nameof(Snowman));

        private static void Summoned(Entity helper, Player.SkillState arcana, string prefab, int health = 0)
        {
            var wizard = arcana.parent;
            if (_creating || !NetManager.SessionActive) return;
            if (NetManager.IsHost) EntitySpawnSync.HostRelay(SummonerBase + wizard.playerID, helper, prefab, helper.transform.position, health, arcana.isUltimate, arcana.IsEmpowered);
            else if (NetManager.IsConnected) _pairs.Summoned(helper, wizard.playerID, prefab, Time.unscaledTime);
        }

        private static void FamiliarStarted(ChargeFamiliar __instance)
        {
            if (__instance.parentEntity is Player) _familiars.Add(__instance);
        }

        private static string FamiliarName(ChargeFamiliar familiar) => nameof(ChargeFamiliar) + familiar.element;

        // -- Giving the ids ------------------------------------------------------------------------

        /// <summary>Guest: the host's wizard has one.</summary>
        internal static void Name(int id, int slot, MinionSpawn news)
        {
            string prefab = news.Prefab;
            if (prefab.StartsWith(nameof(ChargeFamiliar), StringComparison.Ordinal))
            {
                _familiarIds[slot + prefab] = id;
                return;
            }
            float since = Time.unscaledTime;
#if DEBUG
            since -= NamedEarlierSec;
#endif
            _pairs.Name(new Named { Id = id, Slot = slot, Prefab = prefab, X = news.X, Y = news.Y, Health = news.Hp, Since = since, Signature = news.Signature, Upgraded = news.Upgraded });
            Pair();
        }

        /// <summary>Guest: one of a cast that the host refused. It is not waited for.</summary>
        internal static void NeverWas(Entity helper) => _pairs.Forget(helper);

        /// <summary>Guest: see MinionPairs.DeathWaits.</summary>
        internal static bool DeathWaits(int id, float waited) => _pairs.DeathWaits(id, waited);

        internal static void Forget(int id)
        {
            _pairs.Forget(id);
            foreach (string gone in _familiarIds.Where(f => f.Value == id).Select(f => f.Key).ToList()) _familiarIds.Remove(gone);
        }

        private static void Tick()
        {
            if (_familiars.Count > 0 && !LoadingScreen.loading) NameFamiliars();
            if (!_pairs.Any || !IsGuest) return;
            Pair();
            float now = Time.unscaledTime;
            while (_pairs.TryMissing(now, IsHere, out var named)) Create(named); // joined later, or the cast was lost
            Entity? unknown;
            while ((unknown = _pairs.NextUnknown(now)) != null)
            {
                ThrottledLog.Info("helper-unknown", $"[Helpers] The host has no {unknown.name}, so it goes here too.");
                KindOf(unknown)?.End(unknown);
            }
        }

        /// <summary>Guest: it does not strike before the host has named it. That strike would be one more than the host's,
        /// and perhaps at another. Its game asks again in every frame.</summary>
        internal static bool WaitsForName(FSM fsm, string? state) => state == AttackState && IsGuest && IsUnnamed(fsm);

        /// <summary>Guest, for the recorder: those that wait for their name.</summary>
        internal static void UnnamedInto(List<Entity> into) => _pairs.UnnamedInto(into);

        // Apart: a method with lambdas makes garbage as soon as it is entered, and every state change of anybody asks.
        private static bool IsUnnamed(FSM fsm) => _pairs.Unnamed(h => h != null && h.fsm == fsm && KindOf(h)?.Target != null)
            || _familiars.Exists(f => f != null && f.fsm == fsm && !EnemyStateSync.HasId(f));

        // The relic creates them on every screen, also for who joins or comes back.
        private static void NameFamiliars()
        {
            _familiars.RemoveAll(f => f == null || f.fsm.currentStateName == DeadState);
            if (!NetManager.SessionActive) return;
            foreach (var familiar in _familiars)
            {
                var wizard = familiar.parentEntity as Player;
                if (wizard == null || EnemyStateSync.HasId(familiar)) continue;
                string name = FamiliarName(familiar);
                if (NetManager.IsHost)
                {
                    EntitySpawnSync.HostRelay(SummonerBase + wizard.playerID, familiar, name, familiar.transform.position, 0);
                    FamiliarCharge.HostNamed(familiar);
                }
                // Two such relics become one, with new familiars. The old one has its id until the host says that it is gone: a
                // new one that took it went in its place.
                else if (_familiarIds.TryGetValue(wizard.playerID + name, out int id) && EnemyStateSync.EntityOf(id) == null)
                    EnemyStateSync.Bind(familiar, id).StartOver();
            }
        }

        private static void Pair()
        {
            while (_pairs.TryPair(out int id, out var helper))
                if (helper != null) Take(helper, id);
        }

        private static void Take(Entity helper, int id)
        {
            var throws = helper is Seeker ? helper.GetComponent<ThrownItem>() : null;
            if (throws != null) throws.ignoreLineLerpPosition = true; // where it is comes from the host now; only the height is the throw's
            EnemyStateSync.Bind(helper, id);
        }

        // -- Guest: one that is missing here. The place is right as soon as the stream drives it. ------------

        private static readonly Predicate<int> IsHere = slot =>
            GameController.playerScripts != null && slot < GameController.playerScripts.Length && SessionLoadout.HasStarted(GameController.playerScripts[slot]);

#if DEBUG
        /// <summary>For join-held: the words are so much older, as on a computer that shows a level so much later.</summary>
        internal static float NamedEarlierSec;
#endif

        private static void Create(Named named)
        {
            var wizards = GameController.playerScripts;
            var wizard = wizards != null && named.Slot < wizards.Length ? wizards[named.Slot] : null;
            Entity? helper = null;
            _creating = true;
            try
            {
                foreach (var kind in Kinds)
                    if (wizard != null && helper == null && kind.Create != null) helper = kind.Create(wizard, named);
            }
            finally { _creating = false; }
            if (helper != null) Take(helper, named.Id);
            else Plugin.Log.LogWarning($"[Helpers] {ThrottledLog.Printable(named.Prefab, 40)} of P{named.Slot} not created");
        }

        private static T? Arcana<T>(Player wizard, Func<T, bool>? which = null) where T : Player.SkillState =>
            wizard.skillsDict.Values.OfType<T>().FirstOrDefault(a => which == null || which(a));

        // The rest is as in the ExecuteSkill of each arcana.
        private static Entity? CreateMinion(Player wizard, Named named)
        {
            var arcana = Arcana<Player.UseBaseMinion>(wizard, a => MinionPrefab(a) != null && MinionPrefab(a).name == named.Prefab);
            if (arcana == null) return null;
            arcana.summonDuration = arcana.skillData.GetValue<float>(StatData.durStr, -1);
            arcana.summonHealth = named.Health;
            arcana.spawnLocation = new Vector2(named.X, named.Y);
            // Not from the arcana here: this screen did not see that cast. Before its Start, which goes by both.
            var minion = arcana.SummonMinion();
            minion.isUltimate = named.Signature;
            minion.isEmpowered = named.Upgraded;
            if (named.Signature) MinionList(arcana).Remove(minion); // it does not count towards the most that a wizard can have
            return minion;
        }

        private static Entity? CreateSeeker(Player wizard, Named named)
        {
            var arcana = Arcana<Player.UseSeekers>(wizard, a => SeekerPrefab(a) != null && SeekerPrefab(a).name == named.Prefab);
            if (arcana == null) return null;
            arcana.duration = arcana.skillData.GetValue<float>(StatData.durStr, -1);
            arcana.spawnHealth = named.Health;
            arcana.CreateSeeker(new Vector2(named.X, named.Y), Vector2.zero);
            arcana.currentSeeker.isEmpowered = named.Upgraded;
            arcana.currentSeeker.SetTransforms(wizard.transform, wizard.transform, wizard.playerSummonsList);
            return arcana.currentSeeker;
        }

        private static Entity? CreateTurret(Player wizard, Named named)
        {
            var arcana = named.Prefab == nameof(Turret) ? Arcana<Player.SummonTurretState>(wizard) : null;
            if (arcana == null) return null;
            var prefab = Player.SummonTurretState.turretPrefab;
            var turret = Place(prefab, named).GetComponent<Turret>();
            turret.name = prefab.name + wizard.skillCategory;
            turret.skillCategory = wizard.skillCategory;
            turret.skillID = arcana.skillID;
            turret.isEnemy = false;
            turret.parentPlayer = wizard;
            wizard.playerSummonsList.Add(turret.gameObject);
            return turret;
        }

        private static Entity? CreateSnowman(Player wizard, Named named)
        {
            var arcana = named.Prefab == nameof(Snowman) ? Arcana<Player.SummonSnowman>(wizard) : null;
            if (arcana == null) return null;
            var snowman = Place(Snowman.Prefab, named).GetComponent<Snowman>();
            snowman.attack.SetAttackInfo(wizard.skillCategory, arcana.skillID, 1, false);
            snowman.parentObject = wizard.gameObject;
            return snowman; // the game never makes that arcana, so there is no upgraded one
        }

        private static GameObject Place(GameObject prefab, Named named) =>
            (GameObject)UnityEngine.Object.Instantiate(prefab, new Vector2(named.X, named.Y), Quaternion.identity);

        // -- Guest: what the host's copy decides ---------------------------------------------------

        /// <summary>The host's has gone without losing its health: its time was up, or there were too many.</summary>
        internal static bool End(Entity helper)
        {
            if (!(helper is BasicMinion) && !(helper is Snowman)) return false; // the others only enter "Dead"
            var kind = KindOf(helper);
            kind?.End(helper);
            return kind != null;
        }

        // Its next Update finds its time over and lets it burst into snow.
        private static void Melt(Entity entity)
        {
            var snowman = (Snowman)entity;
            if (WindsUp(snowman)) UnityEngine.Object.Destroy(snowman.gameObject); // its time has not begun
            else ChaosStopwatch.Stop(LifeTime(snowman));
        }

        private static bool MayEnd(BasicMinion __instance)
        {
            var puppet = IsOne(__instance) ? EnemyStateSync.PuppetOf(__instance) : null;
            return puppet == null || puppet.HostDead;
        }

        // The game then rolls a place close by and keeps it in the same argument.
        private static void HasGoneHome(BasicMinion __instance, bool __result, Vector2 __0, Vector2 __state)
        {
            if (__result && NetManager.IsHost) EnemyStateSync.WentHome(__instance, __state, __0);
        }

        private static bool MayTeleport(BasicMinion __instance, Vector2 __0, ref bool __result, out Vector2 __state)
        {
            __state = __0;
            if (EnemyStateSync.PuppetOf(__instance) == null) return true;
            __result = false;
            return false;
        }

#if DEBUG
        internal static int EnemysJumps; // guest: shown on this screen
#endif

        /// <summary>Guest: whether the host's minion went to its wizard, or an enemy's to its summoner, at once. Shows that as the game does.</summary>
        internal static bool Jumped(Entity? entity, EnemyStateEntry before, EnemyStateEntry now)
        {
            if (!(entity is BasicMinion minion)) return false;
            Vector2 from = new Vector2(before.X, before.Y), to = new Vector2(now.X, now.Y);
            bool isTold = now.TellsOfAWayHome(before);
            if (!isTold && !now.MayHaveGoneHome(before, AttackState)) return false;
            if (!isTold && Vector2.Distance(from, to) < (minion.isEnemy ? EnemysJump : Jump)) return false;
            // The game puts the body to the summoner itself, lets the physics take it to a place close by and shows the puff in the same call. The sound
            // goes by the place that it is given, but the puff of an earth, lightning, wind or chaos minion by the body: so it is around the
            // summoner, and was up to 2.8 units beside on guests (enemies-earth 2026-12-28_18-53-43, 82.9 s).
            var body = minion.transform;
            Vector3 stood = body.position;
            body.position = new Vector3(from.x, from.y, stood.z);
            minion.PlaySpawnEffect(from);
            body.position = isTold ? new Vector3(now.GoalX, now.GoalY, stood.z) : new Vector3(to.x, to.y, stood.z);
            minion.PlaySpawnEffect(to);
            body.position = stood;
#if DEBUG
            if (minion.isEnemy) EnemysJumps++;
#endif
            return true;
        }

        // -- Whom it goes for ----------------------------------------------------------------------

        /// <summary>Host: the id of what it strikes at.</summary>
        internal static int TargetId(Entity helper)
        {
            var info = TargetOf(helper);
            var target = info?.entity;
            if (target is Player && target != null) return StrikeWord.Wizard; // in the stream anyway
            var netId = target != null ? target.GetComponent<EnemyNetId>() : null;
            if (netId != null && netId.Id >= 0) return netId.Id;
            // A decoy, a boulder, a wall of stone. The word was that of a wizard and named none, so the copy waited, unless its own search had found something.
            if (info?.hurtBoxTransform == null) return StrikeWord.Nobody;
            Vector2 way = info.hurtBoxTransform.position - helper.transform.position;
            return StrikeWord.That(Heading.Of(way.x, way.y));
        }

        // It can be gone on this screen: the ice decoy of a dash burst in the frame in which a familiar went for it (playthrough-earth 2026-12-30_17-08-13, 1209.0 s,
        // on the screen of the familiar's own wizard). Then the helper goes that way all the same.
        private static TargetInfo? InfoThatWay(Entity helper, byte way)
        {
            Vector2 from = helper.transform.position;
            Heading.Read(way, out float x, out float y);
            var direction = new Vector2(x, y);
            var here = GameController.enemies.FindAll(IsThatWay);
            if (GameController.pvpOn) here.AddRange(GameController.allies.FindAll(IsThatWay));
            var found = Nameless.Find(way, from, here);
            return found != null ? Entity.GetTargetInfoFromObject(found, Vector2.Distance(found.transform.position, from))
                : InfoOf(helper, helper.transform.position + (Vector3)(FarOff * direction));

            bool IsThatWay(GameObject one)
            {
                if (one == null || one == helper.gameObject) return false;
                Vector2 to = Nameless.PlaceOf(one) - from;
                return to.magnitude <= FarOff && Vector2.Angle(to, direction) <= SameWay;
            }
        }

        private const float FarOff = 8f;    // farther than a familiar flies: the mark goes with the helper, and it never thinks itself close enough before the host's word
        private const float SameWay = 20f;  // degrees

        private static TargetInfo? InfoOf(EnemyNetId puppet, int target)
        {
            byte way = StrikeWord.WayOf(target);
            if (way != 0) return InfoThatWay(puppet.Entity, way);
            var enemy = target >= 0 ? EnemyStateSync.EntityOf(target) : null;
            if (enemy == null && target >= 0 && EnemyStateSync.Fell(target, out var fellAt)) return InfoOf(puppet.Entity, fellAt);
            return enemy == null ? EnemyTarget.FromHost(puppet)
                : Entity.GetTargetInfoFromObject(enemy.gameObject, Vector2.Distance(enemy.transform.position, puppet.transform.position));
        }

        // Whom it struck at has fallen since: a death is told at once, and an attack is shown a little later. With nobody else left the strike never came. A familiar's charge
        // began in the frame in which the last four enemies fell, and neither guest saw it wind up or fly (playthrough-loop 2026-12-28_17-12-09, 1484.0 s).
        // So it goes for the place.
        private static TargetInfo? InfoOf(Entity helper, Vector3 place)
        {
            var info = Entity.GetTargetInfoFromObject(helper.gameObject, Vector2.Distance(place, helper.transform.position));
            if (info != null) info.hurtBoxTransform = MarkAt(helper, place);
            return info;
        }

        private static Transform MarkAt(Entity helper, Vector3 place)
        {
            var mark = helper.transform.Find(AimMark);
            if (mark == null)
            {
                mark = new GameObject(AimMark).transform;
                mark.parent = helper.transform;
            }
            mark.position = place;
            return mark;
        }

        /// <summary>Guest: before a state starts. It never waits for a target: the host's helper strikes, so the copy does, if nothing else is known the way it looks.
        /// False only for a helper without a body to strike from.</summary>
        internal static bool Aim(EnemyNetId puppet, EnemyStateEntry entry)
        {
            var kind = KindOf(puppet.Entity);
            if (kind?.Target == null || entry.State != AttackState) return true;
            var target = InfoOf(puppet, entry.HasGoal ? (int)entry.GoalX : StrikeWord.Wizard);
            if (target != null) kind.Aim!(puppet.Entity, target);
            else if (puppet.Entity is BasicMinion minion) minion.UpdateTargetInfo();
            if (kind.Target(puppet.Entity)?.hurtBoxTransform == null)
            {
                Vector2 ahead = Entity.GetFacingDirectionVector(puppet.Entity.facingDirection);
                kind.Aim!(puppet.Entity, InfoOf(puppet.Entity, puppet.transform.position + (Vector3)(FarOff * ahead))!);
                ThrottledLog.Info("helper-aims-ahead", $"[EnemySync] {puppet.name} {puppet.Id}: what it strikes at is not here (word {(entry.HasGoal ? entry.GoalX : StrikeWord.Wizard)}, wizard {puppet.Target}); it strikes the way it looks");
            }
            if (puppet.Entity is BasicMinion striker && entry.HasGoal && entry.GoalNumber == EnemyStateSync.StrikeNumber && entry.GoalHeading != 0)
                AimThatWay(striker, entry.GoalHeading);
            return kind.Target(puppet.Entity)?.hurtBoxTransform != null;
        }

        // Where the attack of a minion starts.
        private static Transform Origin(BasicMinion minion) =>
            minion is ChaosMinion chaos ? ChaosCore(chaos) : minion.hurtBoxTransform != null ? minion.hurtBoxTransform : minion.transform;

        /// <summary>Host: which way a minion strikes at its target, see Heading; 0 for the other helpers. Where the target stands on
        /// the minion, hundredths decide the way: a chaos minion fired left on the host and right on a guest, whose copy of the enemy
        /// was 0.16 behind (spells-chaos 2026-12-28_16-41-37, 193.0 s). So the host says the way.</summary>
        internal static byte StrikeWay(Entity helper)
        {
            var target = helper is BasicMinion minion ? minion.closestTargetInfo?.hurtBoxTransform : null;
            if (target == null) return 0;
            Vector2 way = target.position - Origin((BasicMinion)helper).position;
            return Heading.Of(way.x, way.y);
        }

        // Guest: the attack that begins now aims that way, at a place as far off as its target is here.
        private static void AimThatWay(BasicMinion minion, byte heading)
        {
            var info = minion.closestTargetInfo;
            if (info?.hurtBoxTransform == null || info.entity == null) return;
            var origin = Origin(minion);
            float far = Mathf.Max(LeastAim, Vector2.Distance(origin.position, info.hurtBoxTransform.position));
            Heading.Read(heading, out float x, out float y);
            var mark = MarkAt(minion, origin.position + new Vector3(x, y, 0f) * far);
            // A copy: what the game's own target info says stays as it is.
            var aimed = Entity.GetTargetInfoFromObject(info.entity.gameObject, far);
            if (aimed == null) return;
            aimed.hurtBoxTransform = mark;
            minion.closestTargetInfo = aimed;
        }

        // A turret looks for the nearest in every frame, also between the shots of one volley.
        private static bool TrackPrefix(Turret __instance)
        {
            var puppet = IsOne(__instance) ? EnemyStateSync.PuppetOf(__instance) : null;
            if (puppet == null || !EnemyStateSync.HostStrikesAt(puppet, out int target)) return true;
            var info = InfoOf(puppet, target);
            if (info == null && target != StrikeWord.Nobody) return true;
            TurretTarget(__instance) = info; // nobody: the volley goes on to where the last one was
            return false;
        }

        private static void Tracked(Turret __instance)
        {
            if (NetManager.IsHost && IsOne(__instance) && __instance.fsm.currentStateName == AttackState)
                EnemyStateSync.HostStrikes(__instance, TargetId(__instance));
        }
    }
}
