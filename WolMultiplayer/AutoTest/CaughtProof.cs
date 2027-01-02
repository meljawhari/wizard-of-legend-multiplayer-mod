#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // caught (2 instances): the arcana that stay on whom they touch (TargetCaughtSync), cast by each wizard at a knight four
    // units away, and with hits between wizards on at the other wizard. On one screen the attack is made to miss:
    //   guest-misses-<arcana>-<target>-<caster>  the host's catches; the guest's must be on the same target
    //   host-misses-<arcana>-<target>-<caster>   the guest's touches, the host's does not; the guest's must catch nobody.
    //                                            It also says that its own did touch: one that flew past proves nothing
    //   guest-ends-UseChaosEraser-<target>-<caster>  the guest's misses and its flight ends just before its target; the host's catches,
    //                                            and its news is kept back until then. The guest's must go on all the same. Without GoesOn in
    //                                            TargetCaughtSync.cs only this one fails
    // An eraser that catches sends a second one on. Where the guest's own touched nobody, that one must fly there too, not go out in the
    // target it starts from. Without NoteTouch in TargetCaughtSync.cs guest-misses and guest-ends of the eraser fail.
    //   last-blow-<arcana>-knight-<caster>       nobody misses and the touch kills the knight: both catch it
    //   after-death-<arcana>-knight-<caster>     the same, and the guest takes up the word of the touch only once the knight is dead there, as in a game now and then. It
    //                                            must catch the fallen one. In TargetCaughtSync.cs, TargetOf, with EntityOf instead of EntityOrFallen only these fail for certain
    //                                            A prison that kills stays where it touched: it counts when it stays there on both screens, as the dead body slides on
    // The rock of Grasping Earth closes around whom it holds (GripSync): the same.
    // swords-<caster>: chaos swords stick in a knight that the host moves to and fro, and their clusters fall at the same
    // places on both screens (ShotPlaceSync).
    // swords-past-end-<co-op|versus>-<caster>: the swords fly for a moment and meet nobody, the host's 0.15 or 0.3 s longer than the guest's. Those wait for the host's word at their end and may strike nobody there.
    // Without HostsWord.StopBlow in SwordTouchSync.MayEnd all four fail with "could still strike".
    // word-first-UseChaosSwordSummon-<knight|wizard>-host: the target stands two units away, so the host's swords stick in their first frame. On the guest's screen that wizard moves slowly, so the word is
    // there before the swords, and they touch nobody by themselves: all the same they must stick to the host's target. Without _early in SwordTouchSync.cs (Hear: only Show) both fail alone.
    // host-misses-UseChaosSwordSummon-<target>-<caster>: the host's swords fly past the target and the guest's stick in it. At the host's word they must go, and fade where the host's did.
    // In SwordTouchSync.cs, Show, without the line that puts it there both fail alone, "a sword faded at".
    // word-first-UseGraspingEarth-upgraded-<knight|wizard>-host: the guest's copy of the wave begins only once the host's word has made the rock. It must be an upgraded one all the same and
    // hold as long as the host's. Without Upgraded in GripSync.MakeRock both fail: it broke 1.1 s early.
    // Then the host alone hits a knight, hit-looks-<case>: the guest must hear what the host hears (HitLooks).
    // before-it-stands-here: on the guest's screen the knight still lies there inactive, as one that a card brings, and comes
    // 0.2 s later: its sound and its number must come too. Without ArrivalOf(entity) == Arrival.ToCome in HitNumbers.cs and
    // HitLooks.cs only this one fails.
    // goes-on: the host moves the knight on right after the blow, before the guest gives up waiting for a blow of its own. Sound and spark belong where the
    // blow was. In HitLooks.cs, IsDone, with PlaceOf(health) alone instead of WhereShown only this one fails.
    // jumped: the other way round. The host's knight is 4 units further on in the very frame of the blow, as after a teleport, and the guest's is not there yet as the news
    // comes. In HitLooks.cs, WhereShown, with "return next.At ?? now;" only this one fails.
    // shocks: the blow also shocks the knight. The first tick of the shock shows nothing, and the guest must not take it for the blow. Without
    // KindOf and "if (!seen) return;" in ShownHits.cs only this one fails.
    // stun-of-two-blows: a long stun and a short one in the same frame. The game keeps the long one, and so must the guest.
    // Without KeepLongerStun in EnemyStateSync.cs the guest has the short one.
    // stun-of-its-own-blow: the next blow, a long stun, has written its length into the knight and not begun its state, as one that kills. The guest shows the
    // stun of the blow before it. With netId.Goal.x = netId.Entity.hitStunDurationModifier in KeepLongerStun it has the long one.
    // card-<case>: the guest has frames of 0.2 s, and its card never opens by itself. The host's enemy gets up; three blows right after it must show
    // three numbers over the guest's, which stands there, and those that come in one frame each have a row. Not hit, it must get up all the same.
    // card-attacks: frames of 0.05 s, and the host's dashes as soon as it is up. The guest's must not lie there for more than one frame of that.
    // Without "attacks ||" in Network/CardWait.cs only this one fails (three frames or more).
    // card-laid-again: a card of the pool that shows how it opened is laid again. Without ShowsItself in CardOpening.cs, or without the "+ 1" in CardWait.MayAskPicture, only this one fails.
    // At a wizard the host must not say that the eraser, prison or ball ended there. Without StaysThere in PropSync.cs these steps fail (guest-misses, guest-ends).
    // armored: the knight takes no colour on the host, as a boss whose armor is on, and must not flash on the guest either. In HitLooks.cs, Show, ask
    // health.flashRedOnHit instead of flashes: only this one fails.
    // own-under-armor: the guest's own blow meets a knight that takes no colour there yet, and the host's does: the flash must come with the
    // host's word. In HitLooks.cs, IsDone, without the line with Flash(health) only this one fails.
    // armor-falls: the armor of a large knight falls on the host. As long as it is still on in the guest's copy no blow may colour that one. In Network/
    // ArmorWatch.cs, ColoursABlow, with "return hostOff" only this one fails.
    // In HitLooks.cs, PlayShield, begin with "return;": hit-looks-shielded fails.
    // Without the fix: in CardOpening.cs, Open, begin with "return;". Expected then: every card-* fails.
    // Two that did come near their target must also stay near it.
    [Scenario("caught")]
    internal sealed class CaughtProof : SweepSession, IAutoTestScenario
    {
        private sealed class Arcana
        {
            public string Id = "";
            public Type Type = typeof(Projectile);
            public string Target = "";
            public float HoldSec, Away = 4f;
            public bool NoLastBlow, Upgraded;
        }

        private static readonly Arcana[] All =
        {
            new Arcana { Id = "UseAquaPrison", Type = typeof(AquaPrisonProjectile), Target = "targetEntity", HoldSec = 0.1f },
            new Arcana { Id = "ShootBallLightning", Type = typeof(BallLightning), Target = "targetEntity", HoldSec = 0.8f }, // charged
            new Arcana { Id = "UseChaosEraser", Type = typeof(ChaosEraser), Target = "hitEntity", HoldSec = 0.1f, NoLastBlow = true },
            new Arcana { Id = Rock, HoldSec = 0.8f, Away = 3f, NoLastBlow = true },                    // charged
        };
        private static readonly Arcana Swords = new Arcana { Id = "UseChaosSwordSummon", Type = typeof(ChaosSwordProjectile), Target = "hitEntity", HoldSec = 0.1f, Away = 2f };

        private const string Rock = "UseGraspingEarth"; // GripSync
        private static readonly Arcana UpgradedRock = new Arcana { Id = Rock, HoldSec = 0.8f, Away = 3f, NoLastBlow = true, Upgraded = true };
        private const string UpgradedRockNumber = "-2", Holds = "holds:";
        private const float SameHold = 0.4f, UpgradedHolds = 3.6f; // seconds: 11 blows 0.375 s apart, and an ordinary one 6 that are 0.5 s apart
        // A wizard is let go after the second pause, so there the upgraded rock is the one that is over sooner: 1.08 s, and an ordinary one 1.33 (2026-12-31_21-51-52 and _21-56-25).
        private const float SameHoldOfWizard = 0.12f, UpgradedHoldsWizard = 1.2f;

        private const string RoomScene = "IceBossLevel"; // a wide, empty room
        private const string Skill = "Skill2", Nobody = "nobody", Unseen = "unseen";
        private const string GuestMisses = "guest-misses", HostMisses = "host-misses", LastBlow = "last-blow", AfterDeath = "after-death", GuestEnds = "guest-ends", WordFirst = "word-first";
        private const int ArcanaSlot = 2;
        private const float ReadySec = 10f, AppearSec = 8f, FlightSec = 3f, RetrySec = 1.5f, AnswerSec = 0.1f, StartedSec = 0.2f;
        private const float Near = 1.5f, StaysWithin = 0.2f;

        private readonly BoolVarStatMod _survive = new BoolVarStatMod("Caught", true, 0);
        private BossRoomEventHandler? _room;
        private bool _cast, _held;
        private float _releaseAt, _pressAt, _answerAt, _holdSec;
        private string _result = Unseen; // this screen's, of this step
        private float _apart;            // the least distance between the target and what caught it
        private Vector2 _stays;          // where what caught it was last
        private int _done, _wentOnBefore, _touchedBefore, _afterDeathBefore, _wordsFirstBefore;
        private const string WentOn = "went-on", SecondFlew = "second-flew", Touched = "touched";
        private bool _secondFlew; // for so long that the game began its glow, 0.47 s
        private static readonly AccessTools.FieldRef<ChaosEraser, Entity> ComesFrom = AccessTools.FieldRefAccess<ChaosEraser, Entity>("ignoreEntity");
        private static readonly AccessTools.FieldRef<ChaosEraser, bool> Glows = AccessTools.FieldRefAccess<ChaosEraser, bool>("chargeEffectStarted");
        private const float EndsBefore = 1f; // units, less than TargetCaughtSync.Reach

        public CaughtProof(IScenarioHost test) : base(test, false)
        {
            InputCapture.SetScriptedProvider(Poll);
            GuestClaims.BelieveAll = true;
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(SoundManager), "PlayAudioWithDistance"), prefix: new HarmonyMethod(typeof(CaughtProof), nameof(Heard)) { priority = Priority.First });
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(Player.UseGraspingEarth), "CreateGraspingWave"), postfix: new HarmonyMethod(typeof(CaughtProof), nameof(WaveMade)));
        }

        private static bool AllFree => IsFree(Wizard(0)) && IsFree(Wizard(Guest));

        // -- Host --------------------------------------------------------------------------------

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            yield return Load(RoomScene);
            yield return Until("wizards-free", 30f, () => AllFree);
            foreach (var arcana in All.Concat(new[] { Swords }))
                if (!Wizard(0).skillsDict.ContainsKey(arcana.Id)) Test.Fail("arcana-exists", "no wizard of the game has " + arcana.Id);
            foreach (var arcana in All)
                foreach (int caster in new[] { 0, Guest })
                {
                    foreach (string who in StepsOf(arcana, false)) yield return EachTime(() => Step(who, arcana, caster, false));
                }
            foreach (int caster in new[] { 0, Guest }) yield return EachTime(() => SwordsIn(caster));
            foreach (int caster in new[] { 0, Guest }) yield return EachTime(() => SwordsPastTheirEnd(caster, false));
            yield return EachTime(() => Step(WordFirst, Swords, 0, false));
            foreach (int caster in new[] { 0, Guest }) yield return EachTime(() => Step(HostMisses, Swords, caster, false));
            yield return EachTime(() => Step(WordFirst, UpgradedRock, 0, false));
            for (int number = 0; number < Hits.Length; number++) yield return EachTime(() => HitAlone(number));
            yield return EachTime(ArmorFalls);
            for (int number = 0; number < CardCases.Length; number++) yield return EachTime(() => LateCard(number));
            yield return Only(LaidAgain, CardLaidAgain);
            GameController.TogglePvpMode(true); // the guest follows
            yield return Wait(1f);
            foreach (var arcana in All)
                foreach (int caster in new[] { 0, Guest })
                {
                    foreach (string who in StepsOf(arcana, true)) yield return EachTime(() => Step(who, arcana, caster, true));
                }
            foreach (int caster in new[] { 0, Guest }) yield return EachTime(() => SwordsPastTheirEnd(caster, true));
            yield return EachTime(() => Step(WordFirst, Swords, 0, true));
            foreach (int caster in new[] { 0, Guest }) yield return EachTime(() => Step(HostMisses, Swords, caster, true));
            yield return EachTime(() => Step(WordFirst, UpgradedRock, 0, true));
            GameController.TogglePvpMode(false);
        }

        private sealed class Hit
        {
            public string Name = "";
            public ElementType Element;
            public bool Critical, Status, Guard, Early, Shocks, Armored, Own, GoesOn, Jumps;
            public int Shield;
            public string[] Heard = { };
        }

        private static readonly Hit[] Hits =
        {
            new Hit { Name = "water-critical", Element = ElementType.Water, Critical = true, Heard = new[] { "ImpactPhysicalHeavy", "ImpactWater" } },
            new Hit { Name = "burn", Element = ElementType.Fire, Status = true, Heard = new[] { "ImpactFire" } },
            new Hit { Name = "shielded", Element = ElementType.Ice, Shield = 500, Heard = new[] { ShieldHolds, "ImpactShield" } },
            new Hit { Name = "guarded", Element = ElementType.Earth, Guard = true, Heard = new[] { "ImpactGuard" } },
            new Hit { Name = "shocks", Element = ElementType.Lightning, Critical = true, Shocks = true, Heard = new[] { Heavy } },
            new Hit { Name = "own-under-armor", Element = ElementType.Fire, Own = true, Heard = new[] { Flash, "ImpactFire" } },
            new Hit { Name = "armored", Element = ElementType.Fire, Armored = true, Heard = new[] { "ImpactFire" } },
            new Hit { Name = "goes-on", Element = ElementType.Fire, GoesOn = true, Heard = new[] { "ImpactFire" } },
            new Hit { Name = "jumped", Element = ElementType.Fire, Jumps = true, Heard = new[] { "ImpactFire" } },
            new Hit { Name = "before-it-stands-here", Element = ElementType.Fire, Early = true, Heard = new[] { "ImpactFire" } },
        };
        private const float GoesOnAfterSec = 0.05f, GoesOnBy = 4f, SamePlace = 1.5f;
        private const string At = "@";
        private static Vector2 _heardAt;

        private static string PlaceText(Vector2 at) => at.x.ToString("F2", CultureInfo.InvariantCulture) + " " + at.y.ToString("F2", CultureInfo.InvariantCulture);

        private static Vector2 PlaceOf(string text)
        {
            float[] xy = text.Split(' ').Select(n => float.Parse(n, CultureInfo.InvariantCulture)).ToArray();
            return new Vector2(xy[0], xy[1]);
        }

        private const string Heavy = "ImpactPhysicalHeavy"; // of a critical blow. The ticks of the shock sound like the rest of the blow
        private const string Listen = "listen", Number = "+number", Go = "go";
        private const string Stunned = "stun-of-two-blows", OwnStun = "stun-of-its-own-blow";
        private const float LiesSec = 0.2f, LongStun = 4f, ShortStun = 0.2f;
        private float _standsAt;
        private int _shownBefore;
        private const string ShieldHolds = "FullShield";
        private static readonly List<string> _heard = new List<string>();
        private static bool _listens;

        // Every sound of a blow goes through PlayWithDistAndSPR, which ends in PlayAudio itself: whoever counts in both counts it twice. The knock
        // of an icicle that the knight runs into takes another way and is no part of the blow. Only the shield's sound goes to PlayAudio at once.
        private static void Struck(string __0, Vector2 __1, bool __runOriginal)
        {
            if (_listens && __runOriginal && __0 != null && __0.StartsWith("Impact", StringComparison.Ordinal)) _heardAt = __1;
            if (_listens && __runOriginal && __0 != null && __0.StartsWith("Impact", StringComparison.Ordinal)) _heard.Add(__0);
        }

        private static void Held(string __0, bool __runOriginal)
        {
            if (_listens && __runOriginal && __0 == ShieldHolds) _heard.Add(__0);
        }

        private const string Flash = "Flash";
        private static readonly Type FlashSteps = AccessTools.FirstInner(typeof(Health), t => t.Name.StartsWith("<FlashRed>", StringComparison.Ordinal));
        private static readonly System.Reflection.FieldInfo FlashStep = AccessTools.Field(FlashSteps, "$PC");

        private static void Flashes(object __instance)
        {
            if (_listens && (int)FlashStep.GetValue(__instance) == 0) _heard.Add(Flash);
        }

        private static void StartListening()
        {
            if (!_listens)
            {
                var harmony = new Harmony("wol.autotest.caught");
                harmony.Patch(AccessTools.DeclaredMethod(typeof(SoundManager), "PlayWithDistAndSPR"), postfix: new HarmonyMethod(typeof(CaughtProof), nameof(Struck)));
                harmony.Patch(AccessTools.DeclaredMethod(typeof(SoundManager), "PlayAudio"), postfix: new HarmonyMethod(typeof(CaughtProof), nameof(Held)));
                harmony.Patch(AccessTools.DeclaredMethod(FlashSteps, "MoveNext"), prefix: new HarmonyMethod(typeof(CaughtProof), nameof(Flashes)));
            }
            _listens = true;
            _heard.Clear();
        }

        private static string AllHeard(Hit hit)
        {
            var all = _heard.Where(s => (!hit.Shocks || s == Heavy) && (s != Flash || hit.Armored || hit.Own)).OrderBy(s => s, StringComparer.Ordinal).ToArray();
            return all.Length == 0 ? "nothing" : string.Join("+", all);
        }

        private const string Stuck = "swords";
        private const float SwordsSec = 5f, MoveSec = 0.15f, MoveUnits = 3f;

        private IEnumerator SwordsIn(int caster)
        {
            if (!Test.Wants("swords-" + NameOf(caster))) yield break;
            Vector2 middle = _room!.transform.Find("BossSpawnPosition").position, at = middle + 3f * Vector2.right;
            PlaceEverywhere(Wizard(caster), middle + Vector2.left);
            PlaceEverywhere(Wizard(1 - caster), middle + 6f * Vector2.left);
            var knight = Enemy.Spawn("Knight", at, Level.levelContainer, false, true, false, true, false);
            HarmlessEnemy.Make(knight);
            knight.health.deathProof.AddMod(_survive);
            yield return Within(2f, () => EnemyStateSync.HasId(knight));
            string slot = caster.ToString();
            Order("arm", Stuck, "0", slot);
            yield return Within(ReadySec, () => HostSays("ready") && Ready(Swords, caster) && GuestSays() == "ready");
            Order("go", Stuck, "0", slot);
            yield return Within(AppearSec, () => SceneThings.All<ChaosSwordProjectile>().Any(IsStuck));
            for (float until = Time.unscaledTime + SwordsSec, move = 0f; Time.unscaledTime < until; move++)
            {
                PlaceEnemy(knight, at + (move % 2 == 0 ? MoveUnits * Vector2.up : Vector2.zero));
                yield return Wait(MoveSec);
            }
            // Those of a wall fall alike anyway and are not counted.
            string wrong = GuestSays() == "" ? "the guest says nothing" : BossSyncProof.CompareShots(GuestSays() == "none" ? "" : GuestSays());
            string name = "swords-" + NameOf(caster);
            if (wrong == "") Test.Pass(name, $"{ShotPlaceSync.Places!.Count} clusters");
            else Test.Fail(name, "of the guest's: " + wrong);
            _done++;
            ShotPlaceSync.Places = null;
            Order("end", Stuck, "0", slot);
            yield return Wait(0.3f);
            knight.health.deathProof.RemoveMod(_survive);
            if (knight != null) knight.health.TakeDamage(new AttackInfo { skillID = "CaughtTest", damage = 99999 });
            yield return Wait(1.5f);
        }

        private const string PastEnd = "swords-past-end";
        private const float FliesSec = 0.1f, LongerSec = 0.15f, LongerOwnSec = 0.3f; // so short that no sword comes to a wall: from the middle one is there within 0.35 s, and its word comes then; the host's so much longer, less than the guest's patience.
        // Those of the host's own wizard longer still, as a guest sees its cast about 0.1 s later
        private static readonly AccessTools.FieldRef<ChaosSwordProjectile, bool> HasTouched = AccessTools.FieldRefAccess<ChaosSwordProjectile, bool>("targetHit");
        private static readonly AccessTools.FieldRef<ChaosSwordProjectile, bool> IsEnding = AccessTools.FieldRefAccess<ChaosSwordProjectile, bool>("resetQueued");
        private static readonly AccessTools.FieldRef<Projectile, int> FlyClock = AccessTools.FieldRefAccess<Projectile, int>("flyStopwatchID");
        private static bool _pastPatched, _pastOn;
        private static int _pastCaster;
        private static string _pastOwnClocks = ""; // flight and life of a sword as the game makes it
        private static int _pastMade, _pastWaited, _pastStrikes; // swords, frames in which one waited, and with its blow on

        private static string PastEndStep(int caster, bool versus) => $"{PastEnd}-{(versus ? "versus" : "co-op")}-{NameOf(caster)}";

        private IEnumerator SwordsPastTheirEnd(int caster, bool versus)
        {
            string name = PastEndStep(caster, versus);
            if (!Test.Wants(name)) yield break;
            Vector2 middle = _room!.transform.Find("BossSpawnPosition").position;
            PlaceEverywhere(Wizard(caster), middle + 5f * Vector2.left);
            PlaceEverywhere(Wizard(1 - caster), middle + new Vector2(-5f, 3f));
            string slot = caster.ToString();
            Order("arm", PastEnd, "0", slot);
            yield return Within(ReadySec, () => HostSays("ready") && Ready(Swords, caster) && GuestSays() == "ready");
            Order("go", PastEnd, "0", slot);
            yield return Within(AppearSec, () => GuestSays().StartsWith("then ", StringComparison.Ordinal));
            string says = GuestSays();
            string[] parts = says.Split(' ');
            string wrong = parts.Length != 4 || parts[2] == "0" ? "proves nothing: none of the guest's waited" : parts[3] != "0" ? "one could still strike while it waited" : "";
            if (wrong == "") Test.Pass(name, $"{says}; a sword's own flight and life {_pastOwnClocks} s");
            else Test.Fail(name, $"{wrong}; a sword's own flight and life {_pastOwnClocks} s; the guest says \"{says}\" (swords, frames in which one waited, and with its blow on)");
            _done++;
            Order("end", PastEnd, "0", slot);
            yield return Wait(0.5f);
        }

        private void ObeyPastEnd(string[] order, bool isNew, float now)
        {
            int caster = int.Parse(order[4]);
            if (order[1] == "arm")
            {
                if (isNew)
                {
                    _cast = false;
                    _pastMade = _pastWaited = _pastStrikes = 0;
                    _pastOn = true;
                    _pastCaster = caster;
                    if (!_pastPatched)
                    {
                        _pastPatched = true;
                        F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.UseChaosSwordSummon), "CreateChaosSword"), postfix: new HarmonyMethod(typeof(CaughtProof), nameof(FliesLonger)));
                        F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(ChaosSwordProjectile), "Update"), postfix: new HarmonyMethod(typeof(CaughtProof), nameof(SwordWaits)));
                    }
                    if (caster == InputCapture.LocalSlot) Equip(Swords.Id);
                }
                if (!Ready(Swords, caster)) return;
                Wizard(caster).cooldownManager.ResetCooldowns();
                Answer(order, "ready");
                return;
            }
            if (order[1] == "end")
            {
                _cast = _pastOn = false;
                return;
            }
            _holdSec = Swords.HoldSec;
            _cast = _pastMade == 0 && caster == InputCapture.LocalSlot;
            if (_pastMade > 0 && !SceneThings.All<ChaosSwordProjectile>().Any()) Answer(order, $"then {_pastMade} {_pastWaited} {_pastStrikes}");
        }

        private static void FliesLonger(ChaosSwordProjectile __result)
        {
            if (!_pastOn || __result == null) return;
            _pastMade++;
            _pastOwnClocks = $"{__result.flyTime:0.00}/{__result.lifeTime:0.00}";
            __result.flyTime = !NetManager.IsHost ? FliesSec : FliesSec + (_pastCaster == 0 ? LongerOwnSec : LongerSec);
            __result.RefreshFlightTime(true);
        }

        private static void SwordWaits(ChaosSwordProjectile __instance)
        {
            if (!_pastOn || NetManager.IsHost || HasTouched(__instance) || IsEnding(__instance) || !ChaosStopwatch.Check(FlyClock(__instance))) return;
            _pastWaited++;
            if (__instance.attackBox.collider.enabled) _pastStrikes++;
        }

        private static bool IsStuck(ChaosSwordProjectile sword) => (bool)AccessTools.Field(typeof(ChaosSwordProjectile), "followTarget").GetValue(sword);

        private static void PlaceEnemy(Enemy enemy, Vector2 at) => EnemyPlaces.Put(enemy, at);

        private IEnumerator HitAlone(int number)
        {
            // The early one does the two stuns as well.
            var told = new[] { "hit-looks-" + Hits[number].Name }.Concat(Hits[number].Early ? new[] { Stunned, OwnStun } : new string[0]);
            if (told.Count(Test.Wants) == 0) yield break;
            var hit = Hits[number];
            Vector2 middle = _room!.transform.Find("BossSpawnPosition").position;
            var knight = Enemy.Spawn("Knight", middle, Level.levelContainer, false, true, false, true, false);
            HarmlessEnemy.Make(knight);
            yield return Within(2f, () => EnemyStateSync.HasId(knight));
            yield return Wait(1f); // the guest has it too
            Order("arm", Listen, number.ToString());
            yield return Within(ReadySec, () => GuestSays() != "");
            StartListening();
            if (hit.Early) Order(Go, Listen, number.ToString());
            if (hit.Shield > 0) knight.health.shieldStat.CurrentValue = hit.Shield; // without the sound
            knight.health.GuardNextAtk = hit.Guard;
            knight.health.flashRedOnHit = !hit.Armored; // the guest's keeps it
            if (hit.Own)
            {
                Order(Go, Listen, number.ToString());
                yield return Within(ReadySec, () => GuestSays() == "ImpactFire");
                if (GuestSays() != "ImpactFire") Test.Fail("own-blow", "of the guest's own blow it says: " + GuestSays());
            }
            // In the same frame, so the news of the blow is on the guest's screen before that of the jump.
            if (hit.Jumps) PlaceEnemy(knight, middle + GoesOnBy * Vector2.right);
            knight.health.TakeDamage(Blow(hit, middle));
            string wanted = string.Join("+", hit.Heard), here = AllHeard(hit);
            if (hit.GoesOn)
            {
                yield return Wait(GoesOnAfterSec);
                PlaceEnemy(knight, middle + GoesOnBy * Vector2.right);
            }
            Vector2 place = _heardAt;
            bool shocked = knight.dotManager.HasDot(ShockDotEffect.shockStatusStr);
            yield return Wait(1f);
            if (hit.Shocks && !shocked) Test.Fail("hit-looks-" + hit.Name, "the blow did not shock the knight");
            string there = hit.Early ? wanted + Number : wanted, guest = GuestSays();
            if (hit.Early)
            {
                yield return StunOfTwoBlows(knight, number);
                yield return StunBeforeTheNext(knight, number);
            }
            if (hit.GoesOn || hit.Jumps)
            {
                string[] parts = guest.Split('@');
                float off = parts.Length == 2 ? Vector2.Distance(PlaceOf(parts[1]), place) : float.MaxValue;
                if (parts[0] == wanted && off <= SamePlace) guest = there;
                else guest += $", which is {off:F1} units from the host's {PlaceText(place)}";
            }
            if (here == wanted && guest == there) Test.Pass("hit-looks-" + hit.Name, wanted);
            else Test.Fail("hit-looks-" + hit.Name, $"the host heard {here}, the guest {guest}, not {there}");
            _done++;
            if (knight != null) knight.health.TakeDamage(new AttackInfo { skillID = "CaughtTest", damage = 99999 });
            yield return Wait(1f);
        }

        private static AttackInfo Blow(Hit hit, Vector2 middle) => new AttackInfo
        {
            skillCategory = Wizard(0).skillCategory, skillID = "CaughtTest", damage = 30, elementType = hit.Element, subElementType = hit.Element,
            critHitChance = hit.Critical ? 2f : 0f, critDmgModifier = 1.5f, isStatusEffect = hit.Status, showDamageEffect = true, showDamageNumber = true,
            entity = hit.Shocks ? Wizard(0) : null, shockChance = hit.Shocks ? 100f : 0f, shockLevel = 1,
            attackerPosition = middle + Vector2.left
        };

        // Guest: its own copy of an attack hits its copy of the knight, which takes no colour in that moment.
        private static void StrikeOwn(Hit hit)
        {
            var knight = EnemyStateSync.Puppets.FirstOrDefault(p => p.Entity is Knight && !p.HostDead);
            if (knight == null) return;
            var health = knight.Entity.health;
            Diagnostics.SyncRecorder.StepApart("the copy of the knight is struck");
            health.flashRedOnHit = false;
            health.TakeDamage(Blow(hit, knight.transform.position));
            health.flashRedOnHit = true;
        }

        // -- Armor that falls on the host first ----------------------------------------------------

        private const string Falls = "armor-falls", ArmorOn = "on", Broken = "broken";
        private int _blowsUnderArmor, _flashesUnderArmor;

        private IEnumerator ArmorFalls()
        {
            if (!Test.Wants(Falls)) yield break;
            Vector2 middle = _room!.transform.Find("BossSpawnPosition").position;
            foreach (int slot in new[] { 0, Guest }) PlaceEverywhere(Wizard(slot), middle + (6f + slot) * Vector2.left);
            var knight = (SuperKnight)Enemy.Spawn("SuperKnight", middle, Level.levelContainer, false, true, false, true, false);
            HarmlessEnemy.Make(knight);
            yield return Within(2f, () => EnemyStateSync.HasId(knight));
            yield return Wait(1f);
            knight.AllowHurtState(false, true, false);
            Order("arm", Falls);
            yield return Within(ReadySec, () => GuestSays() == ArmorOn);
            bool ready = GuestSays() == ArmorOn;
            Order(Go, Falls);
            yield return Wait(0.3f); // some blows while both have it
            knight.AllowHurtState(true, false, false);
            yield return Within(3f, () => GuestSays().StartsWith(Broken, StringComparison.Ordinal));
            string says = GuestSays();
            if (ready && says == Broken + " 0") Test.Pass(Falls, "no blow coloured the guest's before its armor broke");
            else Test.Fail(Falls, !ready ? "the guest's never had its armor on" : !says.StartsWith(Broken, StringComparison.Ordinal) ? "the guest's armor never broke: " + says
                : says.Substring(Broken.Length) + " blows coloured the guest's while its armor was on");
            _done++;
            if (knight != null) knight.health.TakeDamage(new AttackInfo { skillID = "CaughtTest", damage = 99999 });
            yield return Wait(1.5f);
        }

        // Guest: strikes its copy every frame until the armor of that one breaks.
        private void ObeyFalls(string[] order, bool isNew)
        {
            if (Test.IsHostRole) return;
            var knight = EnemyStateSync.Puppets.FirstOrDefault(p => p.Entity is SuperKnight && !p.HostDead);
            if (knight == null) return;
            bool off = EnemyArmor.IsOff(knight.Entity);
            if (order[1] != Go)
            {
                Answer(order, off ? "off" : ArmorOn);
                return;
            }
            if (isNew)
            {
                StartListening();
                _blowsUnderArmor = _flashesUnderArmor = 0;
            }
            if (!off)
            {
                Diagnostics.SyncRecorder.StepApart("the copy of the knight is struck");
                int before = _heard.Count(s => s == Flash);
                knight.Entity.health.TakeDamage(Blow(new Hit { Element = ElementType.Fire }, knight.transform.position));
                _blowsUnderArmor++;
                _flashesUnderArmor += _heard.Count(s => s == Flash) - before;
            }
            Answer(order, off && _blowsUnderArmor > 0 ? $"{Broken} {_flashesUnderArmor}" : ArmorOn);
        }

        // -- A card on a slow screen -------------------------------------------------------------

        private const string LateCards = "card", Slow = "slow";
        private const int SlowFrameMs = 200, DashFrameMs = 50, Blows = 3;
        private const float BlowEverySec = 0.04f, CardLimitSec = 6f, UpWithinSec = 1.2f; // a blow or a state, three slow frames, and the answer
        private sealed class CardCase { public string Name = "", Enemy = ""; public bool Hit, Dash; }
        private static readonly CardCase[] CardCases =
        {
            new CardCase { Name = "small-hit", Enemy = "Knight", Hit = true },
            new CardCase { Name = "big-hit", Enemy = "SuperKnight", Hit = true },
            new CardCase { Name = "small-not-hit", Enemy = "Knight" },
            new CardCase { Name = "attacks", Enemy = "Knight", Dash = true },
        };
        private bool _slow;
        private int _laidWhileBusy; // frames

        private IEnumerator LateCard(int number)
        {
            if (!Test.Wants("card-" + CardCases[number].Name)) yield break;
            var which = CardCases[number];
            Vector2 middle = _room!.transform.Find("BossSpawnPosition").position;
            foreach (int slot in new[] { 0, Guest }) PlaceEverywhere(Wizard(slot), middle + (6f + slot) * Vector2.left);
            Order("arm", LateCards, number.ToString());
            yield return Within(ReadySec, () => GuestSays() != "");
            var enemy = Enemy.Spawn(which.Enemy, middle, Level.levelContainer, false, true, true, true, false);
            HarmlessEnemy.Make(enemy);
            enemy.health.deathProof.AddMod(_survive);
            yield return Within(CardLimitSec, () => enemy.gameObject.activeInHierarchy);
            bool stood = enemy.gameObject.activeInHierarchy;
            yield return null; // it has its health now
            float from = Time.unscaledTime;
            for (int i = 0; which.Hit && i < Blows; i++)
            {
                enemy.health.TakeDamage(new AttackInfo
                {
                    skillCategory = Wizard(0).skillCategory, skillID = "CaughtTest", damage = 5 + i, showDamageEffect = true, showDamageNumber = true,
                    attackerPosition = middle + Vector2.left
                });
                yield return Wait(BlowEverySec);
            }
            if (which.Dash) enemy.fsm.ChangeState("BasicDash", true);
            string wanted = which.Hit ? $"up {Blows} rows" : "up 0";
            bool Good() => which.Dash ? GuestSays() == wanted + InTime(0) || GuestSays() == wanted + InTime(1) : GuestSays() == wanted;
            yield return Within(UpWithinSec, Good);
            string name = "card-" + which.Name, detail = $"{GuestSays()} after {Time.unscaledTime - from:F2} s";
            if (stood && Good()) Test.Pass(name, detail);
            else Test.Fail(name, stood ? $"the guest: {detail}, not {wanted}" : "the host's card never opened");
            _done++;
            Order("end", LateCards, number.ToString());
            yield return Wait(0.5f);
            enemy.health.deathProof.RemoveMod(_survive);
            if (enemy != null) enemy.health.TakeDamage(new AttackInfo { skillID = "CaughtTest", damage = 99999 });
            yield return Wait(1.5f);
        }

        // Laid in a LateUpdate, as a guest does with the news: scenarios are run from there too.
        private IEnumerator CardLaidAgain()
        {
            var card = PoolManager.GetPoolItem<global::Arcana>("Arcana");
            var fields = Traverse.Create(card);
            var picture = fields.Field("animEffect").GetValue<AnimEffect>();
            fields.Field("objRef").SetValue(null);
            fields.Field("spawnPlayed").SetValue(true);
            fields.Field("flipPlayed").SetValue(true);
            picture.ignoreAnimCheck = true; // it stays when it is over
            picture.PlayAnim("SummonEntity", 1f);
            for (int i = 0; i < 3; i++) yield return null;
            bool wasOpen = picture.GetAnimTime() >= 1f;
            card.Spawn();
            fields.Field("spawnPlayed").SetValue(false);
            fields.Field("flipPlayed").SetValue(false);
            for (int i = 0; i < 3; i++) yield return null;
            bool early = fields.Field("spawnPlayed").GetValue<bool>();
            if (wasOpen && !early) Test.Pass(LaidAgain, "it is laid out first");
            else Test.Fail(LaidAgain, early ? "it turns at once" : "it had not opened before");
            _done++;
            yield return Within(CardLimitSec, () => fields.Field("flipPlayed").GetValue<bool>());
            yield return Wait(1f);
        }

        private static string InTime(int frames) => $" after {frames} frames";

        private void ObeyLateCard(string[] order, bool isNew)
        {
            if (Test.IsHostRole) return;
            if (isNew)
            {
                _slow = order[1] == "arm";
                _laidWhileBusy = 0;
                _shownBefore = HitNumbers.Shown;
                HitNumbers.MostAtOnce = 0;
                _seenInRows = _seenInOne = false;
            }
            if (!_slow)
            {
                if (isNew) SetCardSpeed(1f);
                return;
            }
            Diagnostics.SyncRecorder.StepApart("the cards do not turn and pictures are long");
            bool dashes = CardCases[int.Parse(order[3])].Dash;
            LaneLink.Nap(dashes ? DashFrameMs : SlowFrameMs);
            SetCardSpeed(0f);
            foreach (var card in SceneThings.All<MultiCard>()) card.enabled = false;
            var puppet = EnemyStateSync.Puppets.FirstOrDefault(p => (p.Entity is Knight || p.Entity is MiniBoss) && !p.HostDead);
            LookAtNumbers();
            if (puppet == null) { Answer(order, Slow); return; }
            if (!puppet.gameObject.activeInHierarchy && EnemyStateSync.IsBusy(puppet)) _laidWhileBusy++;
            Answer(order, (puppet.gameObject.activeInHierarchy ? "up " : "lies ") + (HitNumbers.Shown - _shownBefore) + (HitNumbers.MostAtOnce < 2 ? "" : _seenInOne ? " in one place" : _seenInRows ? " rows" : " not seen") + (dashes ? InTime(_laidWhileBusy) : ""));
        }

        private bool _seenInRows, _seenInOne; // numbers that began together: one above the other, or on the same spot
        private const float InOnePlace = 0.4f; // half of HitNumbers.RowHeight
        private static readonly AccessTools.FieldRef<OverheadNumber, bool> Flies = AccessTools.FieldRefAccess<OverheadNumber, bool>("isRunning");
        private static readonly AccessTools.FieldRef<OverheadNumber, float> Flown = AccessTools.FieldRefAccess<OverheadNumber, float>("flyTimePercentage");

        // The numbers themselves, which fly for half a second. The mod only knows that it meant to put them in rows.
        private void LookAtNumbers()
        {
            var all = SceneThings.All<OverheadNumber>().Where(number => Flies(number)).ToList();
            for (int i = 0; i < all.Count; i++)
                for (int j = 0; j < i; j++)
                {
                    if (Flown(all[i]) != Flown(all[j])) continue; // one of an earlier frame
                    if (Vector2.Distance(all[i].transform.position, all[j].transform.position) < InOnePlace) _seenInOne = true;
                    else _seenInRows = true;
                }
        }

        private static void SetCardSpeed(float speed)
        {
            foreach (var card in SceneThings.All<global::Arcana>()) card.GetComponent<Animator>().speed = speed;
        }

        private IEnumerator StunOfTwoBlows(Enemy knight, int number)
        {
            Order(Stunned, Listen, number.ToString());
            yield return Within(ReadySec, () => GuestSays() != "");
            foreach (float stun in new[] { LongStun, ShortStun })
                knight.health.TakeDamage(new AttackInfo
                {
                    skillCategory = Wizard(0).skillCategory, skillID = "CaughtTest", damage = 1, canHitStun = true, hitStunDurationModifier = stun,
                    attackerPosition = (Vector2)knight.transform.position + Vector2.left
                });
            float here = knight.hitStunDurationModifier;
            yield return Within(1f, () => Mathf.Abs(StunThere() - here) < 0.05f);
            string detail = $"{here:F2} on the host, {StunThere():F2} on the guest";
            if (here > 5f * ShortStun && Mathf.Abs(StunThere() - here) < 0.05f) Test.Pass(Stunned, detail);
            else Test.Fail(Stunned, detail);
        }

        private IEnumerator StunBeforeTheNext(Enemy knight, int number)
        {
            yield return Within(ReadySec, () => knight.fsm.currentStateName != "Hurt");
            Order(OwnStun, Listen, number.ToString());
            yield return Within(ReadySec, () => GuestSays() == "none");
            knight.health.TakeDamage(new AttackInfo
            {
                skillCategory = Wizard(0).skillCategory, skillID = "CaughtTest", damage = 1, canHitStun = true, hitStunDurationModifier = 1f,
                attackerPosition = (Vector2)knight.transform.position + Vector2.left
            });
            float its = knight.hitStunDurationModifier;
            knight.hitStunDurationModifier = LongStun;
            yield return Within(1f, () => StunThere() >= 0f);
            string there = GuestSays();
            knight.hitStunDurationModifier = its;
            string detail = $"{its:F2} on the host, {there} on the guest";
            if (float.TryParse(there, NumberStyles.Float, CultureInfo.InvariantCulture, out float stun) && Mathf.Abs(stun - its) < 0.05f) Test.Pass(OwnStun, detail);
            else Test.Fail(OwnStun, detail);
        }

        private float StunThere() => float.TryParse(GuestSays(), NumberStyles.Float, CultureInfo.InvariantCulture, out float stun) ? stun : -1f;

        private static string StunHere()
        {
            foreach (var puppet in EnemyStateSync.Puppets)
                if (puppet.Entity is Knight knight && knight.fsm != null && knight.fsm.currentStateName == "Hurt")
                    return knight.hitStunDurationModifier.ToString("F2", CultureInfo.InvariantCulture);
            return "none";
        }

        private static string NameOfStep(string who, Arcana arcana, int caster, bool wizard) => $"{who}-{arcana.Id}{(arcana.Upgraded ? "-upgraded" : "")}-{(wizard ? "wizard" : "knight")}-{NameOf(caster)}";

        private IEnumerator Step(string who, Arcana arcana, int caster, bool wizard)
        {
            if (!Test.Wants(NameOfStep(who, arcana, caster, wizard))) yield break;
            Vector2 middle = _room!.transform.Find("BossSpawnPosition").position;
            int other = 1 - caster;
            PlaceEverywhere(Wizard(caster), middle + Vector2.left);
            PlaceEverywhere(Wizard(other), wizard ? middle + (arcana.Away - 1f) * Vector2.right : middle + 6f * Vector2.left);
            Enemy? knight = null;
            string target;
            if (wizard) target = "w" + other;
            else
            {
                knight = Enemy.Spawn("Knight", middle + (arcana.Away - 1f) * Vector2.right, Level.levelContainer, false, true, false, true, false);
                HarmlessEnemy.Make(knight); // it does not strike
                if (!DealsDeath(who)) knight.health.deathProof.AddMod(_survive);
                yield return Within(2f, () => EnemyStateSync.HasId(knight));
                target = "e" + knight.GetComponent<EnemyNetId>().Id;
            }

            string number = arcana == Swords ? SwordsNumber : arcana == UpgradedRock ? UpgradedRockNumber : Array.IndexOf(All, arcana).ToString(), slot = caster.ToString();
            var problems = new List<string>();
            Order("arm", who, number, slot);
            yield return Within(ReadySec, () => HostSays("ready") && Ready(arcana, caster) && GuestSays() == "ready");
            if (GuestSays() != "ready") problems.Add("the guest is not ready");
            if (knight != null && DealsDeath(who))
            {
                // Only now: its first frame (Enemy.Start) fills its health up again. Until package LASTPLACE2 every knight of these steps had 190 and outlived the touch.
                yield return Wait(StartedSec);
                knight.health.CurrentHealthValue = 1;
            }
            int endsTold = PropSync.EndsTold;
            Order("go", who, number, slot);
            yield return Within(AppearSec, () => _result != Unseen && !GuestSays().StartsWith(Unseen, StringComparison.Ordinal) && GuestSays() != "");
            yield return Wait(FlightSec);
            if (arcana == UpgradedRock) yield return Wait(UpgradedHolds - FlightSec + 2f); // until it has broken on both

            string wanted = who == HostMisses ? Nobody : target;
            string[] guest = GuestSays().Split(' ');
            if (_result == Unseen) problems.Add("nothing of the arcana came out on the host: see its log for a cast that was refused");
            else if (_result != wanted) problems.Add($"the host's caught {_result}, not {wanted}");
            bool flewPast = arcana == Swords && who == HostMisses; // the guest's stick at first, as they always did, and go at the host's word
            if (flewPast) { if (!guest.Contains(At)) problems.Add("proves nothing: none of the guest's stuck by itself"); }
            else if (guest[0] != wanted) problems.Add($"the guest's caught {guest[0]}, not {wanted}");
            else if (wanted != Nobody && (guest.Length < 2 || float.Parse(guest[1], CultureInfo.InvariantCulture) > Near))
            {
                // A prison whose touch kills stays where it touched, on both screens; it follows only a living target. The dead body slides on, on the guest before the word of the touch is here:
                // 1.57 to 2.04 units from a prison that lay just where the host's did (2026-12-30_06-32-41, after-death and two of last-blow).
                float off = DealsDeath(who) ? OffPlace(guest) : float.MaxValue;
                if (off > StaysWithin) problems.Add("the guest's was never near its target" + (DealsDeath(who) ? $", nor where the host's stayed: {off:F2} units from there" : ""));
            }
            if (wizard && wanted != Nobody && arcana.Id != Rock && PropSync.EndsTold > endsTold) problems.Add("the host said that it had ended at the wizard");
            if (who == HostMisses && !flewPast && !guest.Contains(Touched)) problems.Add("proves nothing: the guest's own touched nobody");
            if (flewPast && FadesApart(guest) is { } fades) problems.Add(fades);
            if (DealsDeath(who) && knight != null && knight.health.CurrentHealthValue > 0) problems.Add($"proves nothing: the knight outlived the touch with {knight.health.CurrentHealthValue}");
            if (who == AfterDeath && !guest.Contains(AfterDeath)) problems.Add("proves nothing: the guest took up the word of the touch before the death");
            if (who == WordFirst && !guest.Contains(WordFirst)) problems.Add($"proves nothing: no word was there before its {(arcana == UpgradedRock ? "wave" : "sword")}");
            if (arcana == UpgradedRock)
            {
                float there = guest.Where(word => word.StartsWith(Holds, StringComparison.Ordinal)).Select(word => float.Parse(word.Substring(Holds.Length), CultureInfo.InvariantCulture)).FirstOrDefault();
                if (wizard ? RockHeld < 0.9f || RockHeld > UpgradedHoldsWizard : RockHeld < UpgradedHolds) problems.Add($"proves nothing: the host's rock held for {RockHeld:F2} s, not as long as an upgraded one");
                if (Mathf.Abs(there - RockHeld) > (wizard ? SameHoldOfWizard : SameHold)) problems.Add($"the guest's rock held for {there:F2} s, the host's for {RockHeld:F2}");
            }
            if (who == GuestEnds && !guest.Contains(WentOn)) problems.Add("the guest's flight had not ended before the host's news");
            if (arcana.Type == typeof(ChaosEraser) && wanted != Nobody)
            {
                if (!_secondFlew) problems.Add("the host's second one did not fly on");
                if (!guest.Contains(SecondFlew)) problems.Add("the guest's second one did not fly on");
            }
            string name = NameOfStep(who, arcana, caster, wizard);
            string detail = $"host {_result} {_apart:F2} {At} {PlaceText(_stays)}, guest {string.Join(" ", guest)}";
            if (problems.Count == 0) Test.Pass(name, detail);
            else Test.Fail(name, $"{string.Join("; ", problems.ToArray())} ({detail})");
            _done++;

            if (knight != null && knight.fsm.currentStateName != "Dead")
            {
                Order("end", who, number, slot);
                yield return Wait(0.3f);
                knight.health.deathProof.RemoveMod(_survive);
                knight.health.TakeDamage(new AttackInfo { skillID = "CaughtTest", damage = 99999 });
            }
            yield return Wait(1.5f);
        }

        // -- Both copies -------------------------------------------------------------------------

        public new void Tick(float now)
        {
            // Nobody walks through the door here, and the boss must not come.
            if (_room == null && SceneManager.GetActiveScene().name == RoomScene) _room = SceneThings.One<BossRoomEventHandler>();
            if (_room != null) _room.GetComponent<Collider2D>().enabled = false;
            if (_room != null && !_wayIsClear) ClearTheWay();
            base.Tick(now);
        }

        // What a guest's ball touched and gives back flies on, and met an icicle of the room (at (10, 37), 2026-12-28_23-51-11). The host's flies past, as here it touches nothing.
        private void ClearTheWay()
        {
            var middle = _room!.transform.Find("BossSpawnPosition");
            if (middle == null) return;
            foreach (var icicle in SceneThings.All<Icicle>())
                if (icicle.transform.position.x > middle.position.x && Mathf.Abs(icicle.transform.position.y - middle.position.y) < WayUnits)
                {
                    icicle.gameObject.SetActive(false);
                    _wayIsClear = true; // the room's own may come a moment after the room
                }
        }
        private const float WayUnits = 4f;
        private bool _wayIsClear;

        private static bool Ready(Arcana arcana, int caster) => AllFree
            && PlayerConfigSync.Is(Wizard(caster).assignedSkills[ArcanaSlot], new RunArcana { Id = arcana.Id, Upgraded = arcana.Upgraded });

        // order: number, stage, who misses, which arcana, slot of the caster
        protected override void Obey(string[] order, bool isNew, float now)
        {
            if (Wizard(0) == null || Wizard(Guest) == null) return;
            foreach (int slot in new[] { 0, Guest })
                if (!Wizard(slot).health.deathProof.CurrentValue) Wizard(slot).health.deathProof.AddMod(_survive);
            if (order[2] == LateCards) { ObeyLateCard(order, isNew); return; }
            if (order[2] == PastEnd) { ObeyPastEnd(order, isNew, now); return; }
            if (order[2] == Falls) { ObeyFalls(order, isNew); return; }
            if (order[2] == Listen)
            {
                bool early = !Test.IsHostRole && Hits[int.Parse(order[3])].Early;
                if (isNew && order[1] == "arm")
                {
                    StartListening();
                    _shownBefore = HitNumbers.Shown;
                    if (early) SetThere(false);
                }
                else if (isNew && order[1] == Go && Hits[int.Parse(order[3])].Own)
                {
                    if (!Test.IsHostRole) StrikeOwn(Hits[int.Parse(order[3])]);
                }
                else if (isNew && order[1] == Go) _standsAt = now + LiesSec;
                if (early && order[1] == Go && _standsAt > 0f && now >= _standsAt)
                {
                    _standsAt = 0f;
                    SetThere(true);
                }
                if (!isNew && now < _answerAt) return;
                _answerAt = now + AnswerSec;
                if (order[1] is Stunned or OwnStun) Answer(order, StunHere());
                else Answer(order, AllHeard(Hits[int.Parse(order[3])]) + (Hits[int.Parse(order[3])].GoesOn || Hits[int.Parse(order[3])].Jumps ? At + PlaceText(_heardAt) : "") + (early && HitNumbers.Shown > _shownBefore ? Number : ""));
                return;
            }
            string who = order[2];
            var arcana = order[3] == UpgradedRockNumber ? UpgradedRock : who == Stuck || who == WordFirst || order[3] == SwordsNumber ? Swords : All[int.Parse(order[3])];
            int caster = int.Parse(order[4]);
            // The guest's knights die only when the host's do.
            if (!Test.IsHostRole && SceneManager.GetActiveScene().name == RoomScene)
                KeepKnightsAlive(_survive, !DealsDeath(who) && order[1] != "end");
            if (order[1] == "end")
            {
                _cast = false;
                TargetCaughtSync.NewsWaits = TargetCaughtSync.NewsAfterDeath = false;
                return;
            }
            if (order[1] == "arm")
            {
                if (isNew)
                {
                    _cast = false;
                    _result = Unseen;
                    _apart = float.MaxValue;
                    _stays = Vector2.zero;
                    _wentOnBefore = TargetCaughtSync.WentOn;
                    _touchedBefore = TargetCaughtSync.TouchedHere;
                    _secondFlew = false;
                    _fades.Clear();
                    _hearsFades = this;
                    _rockSince = _rockUntil = 0f;
                    _heldWave = null;
                    _rockFirst = false;
                    _waitsForWord = arcana == UpgradedRock && !Test.IsHostRole ? this : null;
                    TargetCaughtSync.NewsWaits = who == GuestEnds && !Test.IsHostRole;
                    TargetCaughtSync.NewsAfterDeath = who == AfterDeath && !Test.IsHostRole;
                    _afterDeathBefore = TargetCaughtSync.AfterDeath;
                    _wordsFirstBefore = SwordTouchSync.WordsFirst;
                    if (who == Stuck) ShotPlaceSync.Places = new List<Vector2>();
                    if (caster == InputCapture.LocalSlot) Equip(arcana.Id, arcana.Upgraded);
                }
                if (!Ready(arcana, caster)) return;
                Wizard(caster).cooldownManager.ResetCooldowns();
                Answer(order, "ready");
                return;
            }
            bool ends = who == GuestEnds && !Test.IsHostRole;
            bool behind = who == WordFirst && arcana == Swords && !Test.IsHostRole;
            if (behind) FallBehind(Wizard(caster));
            Watch(arcana, caster, ends || behind || who == (Test.IsHostRole ? HostMisses : GuestMisses), ends);
            _holdSec = arcana.HoldSec;
            _cast = _result == Unseen && caster == InputCapture.LocalSlot;
            if (now < _answerAt) return;
            _answerAt = now + AnswerSec;
            if (who == Stuck) Answer(order, ShotPlaceSync.Places!.Count == 0 ? "none" : BossSyncProof.Bursts());
            else Answer(order, $"{_result} {Mathf.Min(_apart, 999f).ToString("F2", CultureInfo.InvariantCulture)}" + (TargetCaughtSync.WentOn > _wentOnBefore ? " " + WentOn : "")
                + (_secondFlew ? " " + SecondFlew : "") + (TargetCaughtSync.TouchedHere > _touchedBefore ? " " + Touched : "")
                + (TargetCaughtSync.AfterDeath > _afterDeathBefore ? " " + AfterDeath : "") + (SwordTouchSync.WordsFirst > _wordsFirstBefore || _rockFirst ? " " + WordFirst : "") + (arcana == UpgradedRock ? " " + Holds + RockHeld.ToString("F2", CultureInfo.InvariantCulture) : "") + (_fades.Count > 0 ? " " + FadesAt + Fades() : "") + (_apart < float.MaxValue ? $" {At} {PlaceText(_stays)}" : ""));
        }

        // Until its swords are out.
        private void FallBehind(Player wizard)
        {
            bool casts = _result == Unseen && wizard.fsm.currentState is Player.UseChaosSwordSummon;
            if (casts) Diagnostics.SyncRecorder.StepApart("the cast is behind on this screen");
            if (casts || _behind) wizard.anim.speed = casts ? BehindSpeed : 1f;
            _behind = casts;
        }

        private const float BehindSpeed = 0.4f; // the swords come after 0.25 s and not after 0.1
        private bool _behind;

        // Swords that touch nobody on the host fade there at the end of their flight. A guest's that had stuck to somebody must do so there too, not where it stuck. The game plays the sound of several
        // in one frame once, so each place where the guest heard one must be one of the host's, and there must be one.
        private const string SwordsNumber = "-1", FadeSound = "ChaosFade", FadesAt = "fades";
        private const float SameFade = 0.5f;
        private const float FliesPast = 6f; // units from the caster; the target stands 2 away, the wall 13
        private static CaughtProof? _hearsFades;
        private readonly List<Vector2> _fades = new List<Vector2>();

        internal static void Heard(string __0, Vector2? __1, Transform? __2)
        {
            if (_hearsFades == null || __0 != FadeSound) return;
            Vector2? at = __2 != null ? (Vector2)__2.position : __1;
            if (at.HasValue) _hearsFades._fades.Add(at.Value);
        }

        private string Fades() => string.Join(";", _fades.Select(at => at.x.ToString("F2", CultureInfo.InvariantCulture) + ":" + at.y.ToString("F2", CultureInfo.InvariantCulture)).ToArray());

        private string? FadesApart(string[] guest)
        {
            string there = guest.Where(word => word.StartsWith(FadesAt, StringComparison.Ordinal)).Select(word => word.Substring(FadesAt.Length)).FirstOrDefault() ?? "";
            if (there == "" || _fades.Count == 0) return $"proves nothing: fades heard on the host \"{Fades()}\", on the guest \"{there}\"";
            var places = there.Split(';').Select(place => place.Split(':').Select(part => float.Parse(part, CultureInfo.InvariantCulture)).ToArray());
            return places.All(place => _fades.Any(at => Vector2.Distance(at, new Vector2(place[0], place[1])) <= SameFade)) ? null : $"a sword faded at {there} on the guest and at {Fades()} on the host";
        }

        // How far from the place of the host's the guest's stayed.
        private float OffPlace(string[] guest)
        {
            int at = Array.IndexOf(guest, At);
            return at < 0 || at + 2 >= guest.Length ? float.MaxValue
                : Vector2.Distance(_stays, new Vector2(float.Parse(guest[at + 1], CultureInfo.InvariantCulture), float.Parse(guest[at + 2], CultureInfo.InvariantCulture)));
        }

        private static void SetThere(bool there)
        {
            foreach (var puppet in EnemyStateSync.Puppets.ToArray())
            {
                if (!(puppet.Entity is Knight)) continue;
                puppet.ActiveFrame = -1;
                Diagnostics.SyncRecorder.StepApart("a knight that lies or stands on this screen only");
                puppet.gameObject.SetActive(there);
            }
        }

        internal static void Equip(string id, bool upgraded = false, bool signature = false)
        {
            var arcana = Own.assignedSkills.Select(PlayerConfigSync.ArcanaOf).ToArray();
            Wardrobe.Put(arcana, ArcanaSlot, new RunArcana { Id = id, Upgraded = upgraded, Signature = signature });
            PlayerConfigSync.GiveArcana(Own, arcana, PlayerConfigSync.ArcanaOf(Own.stockSkill));
            PlayerConfigSync.Hurry();
        }

        private void WatchRock(bool misses)
        {
            foreach (var wave in SceneThings.All<GraspingEarthWave>())
            {
                if (_result == Unseen) _result = Nobody;
                if (misses) wave.targetEntity = null;
            }
            foreach (var rock in SceneThings.All<GraspingEarth>())
            {
                See(rock, rock.targetEntity!);
                if (rock.targetEntity == null || RockIsOver(rock)) continue;
                if (_rockSince == 0f) _rockSince = Time.time;
                _rockUntil = Time.time;
                if (_heldWave == null) continue;
                _rockFirst = true;
                _heldWave.enabled = true;
                _heldWave = null;
            }
        }

        // The guest's copy of the wave begins only once the host's word has made the rock, as it can happen with an enemy close by.
        private static CaughtProof? _waitsForWord;
        private GraspingEarthWave? _heldWave;
        private bool _rockFirst;
        private float _rockSince, _rockUntil; // time of the game
        private float RockHeld => _rockUntil - _rockSince;
        private static readonly AccessTools.FieldRef<GraspingEarth, bool> RockIsOver = AccessTools.FieldRefAccess<GraspingEarth, bool>("durationComplete");
        private static readonly AccessTools.FieldRef<Player.UseGraspingEarth, GraspingEarthWave> WaveOf = AccessTools.FieldRefAccess<Player.UseGraspingEarth, GraspingEarthWave>("currentWave");

        internal static void WaveMade(Player.UseGraspingEarth __instance)
        {
            var wave = WaveOf(__instance);
            if (_waitsForWord == null || wave == null) return;
            Diagnostics.SyncRecorder.StepApart("the wave begins later on this screen");
            wave.enabled = false; // before its Start
            _waitsForWord._heldWave = wave;
            _waitsForWord = null;
        }

        private void See(Component what, Entity target)
        {
            if (target == null) return;
            var id = target.GetComponent<EnemyNetId>();
            _result = target is Player wizard ? "w" + wizard.playerID : id != null ? "e" + id.Id : target.name;
            _apart = Mathf.Min(_apart, Vector2.Distance(what.transform.position, target.transform.position));
            _stays = what.transform.position;
        }

        private void Watch(Arcana arcana, int caster, bool misses, bool ends)
        {
            if (arcana.Id == Rock) { WatchRock(misses); return; }
            foreach (Projectile flying in SceneThings.All(arcana.Type))
            {
                bool caught = (bool)AccessTools.Field(arcana.Type, "targetHit").GetValue(flying);
                if (!caught)
                {
                    // The second one flies as in the game.
                    if (flying is ChaosEraser second && ComesFrom(second) != null)
                    {
                        _secondFlew |= Glows(second);
                        continue;
                    }
                    if (_result == Unseen) _result = Nobody;
                    if (misses && flying.attackBox != null)
                        foreach (var touch in flying.attackBox.GetComponentsInChildren<Collider2D>()) touch.enabled = false;
                    // The room is too short for the host's sword to end by its time: at the wall it says another word, with a place that guests always used (rehearsal of 31 Dec 05:34).
                    if (misses && Test.IsHostRole && arcana == Swords && flying.transform.position.x > Wizard(caster).transform.position.x + FliesPast)
                    {
                        Vector2 over = flying.transform.position;
                        if (!_fades.Contains(over)) _fades.Add(over);
                        flying.ResetProjectile();
                        continue;
                    }
                    if (ends && flying.moveVector != Vector2.zero && AtItsTarget(flying, caster))
                    {
                        flying.ResetProjectile();
                        TargetCaughtSync.NewsWaits = false;
                    }
                    continue;
                }
                var target = (Entity)AccessTools.Field(arcana.Type, arcana.Target).GetValue(flying);
                See(flying, target);
            }
        }

        // It flies to the right. A long frame can carry it past its target.
        private static bool AtItsTarget(Projectile flying, int caster)
        {
            bool Reached(Entity it) => it.transform.position.x - flying.transform.position.x < EndsBefore;
            return GameController.pvpOn ? Reached(Wizard(1 - caster)) : EnemyStateSync.Puppets.Any(p => p.Entity is Knight && Reached(p.Entity));
        }

        private InputState Poll()
        {
            var state = new InputState { AimVector = Vector2.right };
            float now = Time.unscaledTime;
            if (_held && now >= _releaseAt)
            {
                _held = false;
                _pressAt = now + RetrySec;
                state.ReleasedButtons.Add(Skill);
            }
            else if (_held) state.HeldButtons.Add(Skill);
            else if (_cast && now >= _pressAt)
            {
                _held = true;
                _releaseAt = now + _holdSec;
                state.PressedButtons.Add(Skill);
                state.HeldButtons.Add(Skill);
            }
            return state;
        }

        private static bool DealsDeath(string who) => who == LastBlow || who == AfterDeath;

        private const string LaidAgain = "card-laid-again";

        // In the order in which they are played.
        private static IEnumerable<string> StepsOf(Arcana arcana, bool wizard)
        {
            yield return GuestMisses;
            yield return HostMisses;
            if (!wizard && !arcana.NoLastBlow)
            {
                yield return LastBlow;
                yield return AfterDeath;
            }
            if (arcana.Type == typeof(ChaosEraser)) yield return GuestEnds;
        }

        public override Func<IEnumerable<string>> StepNames => () =>
            new[] { false, true }.SelectMany(wizard => All.SelectMany(arcana => new[] { 0, Guest }.SelectMany(caster => StepsOf(arcana, wizard).Select(who => NameOfStep(who, arcana, caster, wizard)))))
                .Concat(new[] { "swords-" + NameOf(0), "swords-" + NameOf(Guest), PastEndStep(0, false), PastEndStep(Guest, false), PastEndStep(0, true), PastEndStep(Guest, true), Stunned, OwnStun, Falls, LaidAgain, NameOfStep(WordFirst, Swords, 0, false), NameOfStep(WordFirst, Swords, 0, true), NameOfStep(WordFirst, UpgradedRock, 0, false), NameOfStep(WordFirst, UpgradedRock, 0, true), NameOfStep(HostMisses, Swords, 0, false), NameOfStep(HostMisses, Swords, Guest, false), NameOfStep(HostMisses, Swords, 0, true), NameOfStep(HostMisses, Swords, Guest, true) })
                .Concat(Hits.Select(hit => "hit-looks-" + hit.Name)).Concat(CardCases.Select(one => "card-" + one.Name));

        protected override void Judge(bool isHost)
        {
            if (!isHost) return; // the host asks the guest
            if (_done > 0) Test.Pass("all-caught", $"{_done} steps");
            else Test.Fail("all-caught", "no step was done");
        }
    }
}
#endif
