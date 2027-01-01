#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // relic-kinds-1 to -3 (2 instances): a relic with an arcana of the kind that it asks for, used the way in which the relic matters. The rows are
    // RelicKindsPlan.Rows. relics-1 to -16 give every relic, and compare its numbers; here one sees what becomes of them: a whole combo, the seconds until an
    // arcana is ready again, how many minions there are and for how long, a jump's damage, a buff's length.
    //   kind-<relic>-<caster>  each row once with the host's wizard and once with the guest's. First without the relic, then with it: on the host the
    //                          number that the row watches must have moved (else "proves nothing"), and both screens must have counted the same
    //                          The relics that give a dash more charges: with the relic gone it holds as many as before.
    //   all-kinds              no row left out
    //   strike-at-once-P0/-P1  (relic-kinds-1) a wizard gets the relic that raises pillars and is hit in the same frame: the guest shows as many pillars as the host.
    //                          Without the fix (RunRestore.TellIfNew: return at once): some or all are missing
    // Each screen counts for itself (KindsLook): strokes, the longest combo, the shots that a relic adds, shots put out, and of each cast its damage, critical
    // chance, whether it was empowered or had a charge, and the seconds until it was ready again.
    // Relics that roll dice have half a chance here, on both screens: with a sure one two screens that each roll for themselves would agree too.
    // Without the fix: in RelicChance.ResetPrefix and WaterPrefix return true at once: kind-ResetCDChance-* and kind-WaterArcanaCountItem-* fail; without
    // "MagicianHat: CheckForActivation" in AttackDice.cs kind-MagicianHat-* and kind-MagicianSet-*.
    // Not in versus: nobody has a relic there (relics-arena).
    [Scenario("relic-kinds-1", 1)]
    [Scenario("relic-kinds-2", 2)]
    [Scenario("relic-kinds-3", 3)]
    internal sealed class RelicKindsProof : SweepSession, IAutoTestScenario
    {
        private const string RoomScene = "IceBossLevel"; // a wide, empty room
        private const string Nothing = "nothing", Pack = "Knight", Shooter = "Archer";
        private const int BasicSlot = 0, DashSlot = 1, ArcanaSlot = 2, OtherSlot = 3;
        private const int MostRounds = 14, LeastCasts = 4, FullCasts = 5, DashTaps = 8, /* a dash lasts for two of them */ PackOf = 3, MostPacks = 14, ManyCharges = KindsLook.ManyCharges;
        private const float ReadySec = 12f, RoundSec = 90f, KillSec = 12f, ToldSec = 2f, AfterSec = 0.6f, AnswerSec = 0.05f;
        private const float HoldSec = 4f, TapEverySec = 0.12f, TapSec = 0.06f, ShotRoundSec = 2f, TurnSec = 0.5f, PressSec = 0.1f, RetrySec = 1f, DashEverySec = 0.35f;
        private const float HalfChance = 0.5f, BasicChance = 1.5f; // of a relic on a basic: divided by the length of the combo and a half

        private static RelicKindsProof? _running;
        private readonly BoolVarStatMod _survive = new BoolVarStatMod("RelicKinds", true, 0);
        private readonly int _part;
        private BossRoomEventHandler? _room;

        // Both screens, this step.
        private KindsLook _look = new KindsLook();
        private RelicKindsPlan.Row? _row;
        private int _caster;
        private bool _with;
        private string _mode = "";
        private float _goAt = float.PositiveInfinity, _answerAt;
        private Player.SkillState? _arcana;
        private readonly List<Open> _open = new List<Open>();
        private int _castsAtGo, _others, _othersAtGo;
        private float _plainCrit;
        private readonly Dictionary<BasicMinion, float> _minions = new Dictionary<BasicMinion, float>(); // since when
        private readonly HashSet<BasicMinion> _oldMinions = new HashSet<BasicMinion>();
        private readonly Player?[] _watched = new Player?[2];
        private readonly HashSet<string> _down = new HashSet<string>();
        private float? _resetChance;

        // Host.
        private readonly Dictionary<string, KindsLook> _plain = new Dictionary<string, KindsLook>();
        private readonly List<string> _problems = new List<string>();
        private KindsLook _here = new KindsLook(), _there = new KindsLook();
        private int _done;

        private sealed class Open
        {
            public KindsLook.OneCast Cast = null!;
            public float Since;
            public bool Cooled;
        }

        public RelicKindsProof(IScenarioHost test, int part) : base(test, false)
        {
            _part = part;
            _running = this;
            InputCapture.SetScriptedProvider(Poll);
            GuestClaims.BelieveAll = true; // the guest gives itself the arcana of the step
            foreach (var type in new[] { typeof(OnBasicAirTwisterItem), typeof(OnBasicEarthDrillItem), typeof(OnBasicFireArcItem), typeof(OnBasicLightningStrikeItem), typeof(OnBasicWaterShotItem) })
                F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(type, "CreateItemEffect"), postfix: new HarmonyMethod(typeof(RelicKindsProof), nameof(RelicShoots)));
            ShotsMeet.TakenByWord = PutOutByWord;
            NegateProjectiles.globalNegateEventHandlers += (by, touched, one, category) =>
            {
                if (_row != null && Wizard(_caster) != null && category == Wizard(_caster).skillCategory) _look.PutOut++;
            };
        }

        // Ended by the host's word where this screen has no blade any more, with spark and sound: put out for its player all the same.
        private void PutOutByWord()
        {
            if (_row != null) _look.PutOut++;
        }

        private static void RelicShoots()
        {
            if (_running != null) _running._look.Shots++;
        }

        private IEnumerable<RelicKindsPlan.Row> Mine => RelicKindsPlan.Rows.Where(row => Test.OnlySome || row.Part == _part);
        private static string NameOfStep(RelicKindsPlan.Row row, int caster) => $"kind-{row.Relic}-{NameOf(caster)}";
        private static bool AllFree => IsFree(Wizard(0)) && IsFree(Wizard(Guest));

        // -- Host --------------------------------------------------------------------------------

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            yield return Load(RoomScene);
            yield return Until("wizards-free", 30f, () => AllFree);
            if (_part == 1 || Test.OnlySome) yield return Only(AtOnce, StrikeAtOnce); // before the first order, from which on nobody can be hurt
            foreach (var row in Mine)
                foreach (int caster in new[] { 0, Guest })
                    yield return Only(NameOfStep(row, caster), () => Step(row, caster));
        }

        private const string AtOnce = "strike-at-once", Pillars = "strikes";
        private const float PillarsSec = 3f, ToldLimitSec = 20f;

        private IEnumerator StrikeAtOnce()
        {
            // From here on. Both screens count from the start of the game, so from lap 2 on the pillars of lap 1 were enough for it.
            Order(Pillars);
            yield return Until("pillars-before", ToldLimitSec, () => GuestSays() != "");
            int[] hereBefore = { PillarsOf(0), PillarsOf(Guest) }, thereBefore = PillarsIn(GuestSays());
            var hit = new bool[2];
            foreach (int slot in new[] { 0, Guest })
            {
                var carried = Wizard(slot).inventory;
                carried.AddItem(RootShield.staticID, false, true);
                hit[slot] = MomentHooks.Apply(MomentThing.Scratch, slot);
                yield return Wait(PillarsSec);
                carried.RemoveItem(RootShield.staticID, true, false);
            }
            Order(Pillars);
            yield return Until("pillars-told", ToldLimitSec, () => GuestSays() != "");
            int[] there = PillarsIn(GuestSays());
            foreach (int slot in new[] { 0, Guest })
            {
                int here = PillarsOf(slot) - hereBefore[slot], guests = there[slot] - thereBefore[slot];
                string detail = $"hit: {hit[slot]}, pillars on the host {here}, on the guest {guests}";
                if (hit[slot] && here > 0 && here == guests) Test.Pass($"{AtOnce}-P{slot}", detail);
                else Test.Fail($"{AtOnce}-P{slot}", detail);
            }
            yield return Until("wizards-free", 30f, () => AllFree);
        }

        private static int PillarsOf(int slot) => RelicStrikes.StrikesOf(slot, RootShield.staticID);

        // The guest's answer: slot 0, slot 1. Without one: -1, which no screen has counted.
        private static int[] PillarsIn(string said)
        {
            string[] both = said.Split(',');
            return both.Length == 2 ? both.Select(int.Parse).ToArray() : new[] { -1, -1 };
        }

        private IEnumerator Step(RelicKindsPlan.Row row, int caster)
        {
            _problems.Clear();
            string key = row.Plain + caster;
            if (row.NeedsPlain && !_plain.ContainsKey(key))
            {
                yield return Run(row, caster, false);
                _plain[key] = _here;
            }
            yield return Run(row, caster, true);
            _plain.TryGetValue(key, out var plain);
            if (!row.NeedsPlain) plain = null;
            string unmoved = RelicKindsPlan.Unmoved(row, _here, plain);
            if (unmoved != "") _problems.Add(unmoved);
            _problems.AddRange(KindsLook.Differences(_here, _there));
            string detail = $"{row.Arcana}, {row.How}; {row.Watch} {KindsLook.Text(_here.Of(row.Watch))}{(plain != null ? ", without it " + KindsLook.Text(plain.Of(row.Watch)) : "")}; host {_here.Told}; guest {_there.Told}";
            if (_problems.Count == 0) Test.Pass(NameOfStep(row, caster), detail);
            else Test.Fail(NameOfStep(row, caster), $"{string.Join("; ", _problems.ToArray())} ({detail})");
            _done++;
        }

        private Vector2 Middle => _room!.transform.Find("BossSpawnPosition").position;

        private void ToTheirPlaces(int caster)
        {
            PlaceEverywhere(Wizard(caster), Middle + Vector2.left);
            PlaceEverywhere(Wizard(1 - caster), Middle + 6f * Vector2.left);
        }

        private IEnumerator Run(RelicKindsPlan.Row row, int caster, bool with)
        {
            string number = Array.IndexOf(RelicKindsPlan.Rows, row).ToString(), who = caster.ToString(), relic = with ? row.Relic : Nothing;
            string without = with ? "" : "without the relic: ";
            string How(bool dashes) => row.How == RelicKindsPlan.KillThenDashes ? dashes ? RelicKindsPlan.Dashes : RelicKindsPlan.Cast : row.How;
            ToTheirPlaces(caster);
            foreach (int slot in new[] { 0, Guest })
            {
                var health = Wizard(slot).health;
                health.CurrentHealthValue = (int)health.healthStat.ModifiedValue / (row.How == RelicKindsPlan.MinionKill && slot == caster ? 2 : 1);
            }
            if (with) yield return Give(row.Relic, caster);
            Order("arm", number, who, relic, "", "");
            yield return Within(ReadySec, () =>
            {
                Wizard(caster).OverdriveProgress = row.How == RelicKindsPlan.Signature ? 100f : 0f; // the host's to give
                return HostSays("ready") && GuestSays() == "ready";
            });
            if (GuestSays() != "ready") _problems.Add(without + "the guest is not ready");
            yield return Wait(AfterSec); // the health is on its way

            var foes = new List<Enemy>();
            if (row.How == RelicKindsPlan.Shot) foes.Add(Foe(Shooter, 4f * Vector2.right, true));
            else if (row.Arcana == RelicKindsPlan.Minion) foes.Add(Foe(Pack, 2f * Vector2.right, row.How != RelicKindsPlan.MinionKill));
            else if (row.How == RelicKindsPlan.ThenKill) foes.Add(Foe(Pack, 3f * Vector2.left, false));
            if (foes.Count > 0) yield return Within(ToldSec, () => foes.All(EnemyStateSync.HasId));
            yield return Wait(foes.Count > 0 ? AfterSec : 0f);
            if (row.How == RelicKindsPlan.MinionKill) foes[0].health.CurrentHealthValue = 1;

            int round = 0;
            if (row.How == RelicKindsPlan.KillThenDashes && with)
            {
                // The host rolls after each kill. Each time the dash's charge has just been spent.
                for (int pack = 0; pack < MostPacks && Charges(caster) < ManyCharges; pack++)
                {
                    ToTheirPlaces(caster);
                    var fall = Enumerable.Range(0, PackOf).Select(i => Foe(Pack, 3f * Vector2.left + (i - 1) * 1.2f * Vector2.up, false)).ToList();
                    yield return Within(ToldSec, () => fall.All(EnemyStateSync.HasId));
                    yield return Wait(AfterSec);
                    int casts = _look.Casts.Count;
                    Order("go", number, who, relic, How(false), (round++).ToString());
                    yield return Within(ToldSec, () => _look.Casts.Count > casts);
                    foreach (var one in fall)
                        if (Charges(caster) < ManyCharges) Fell(one, Wizard(caster));
                        else Remove(one);
                    yield return Wait(0.2f);
                }
                if (Charges(caster) < ManyCharges) _problems.Add($"proves nothing: {MostPacks * PackOf} kills gave no free dashes");
            }

            int most = !with || !row.ByChance ? row.How == RelicKindsPlan.Again ? FullCasts : 1 : MostRounds;
            for (int i = 0; i < most; i++)
            {
                if (i > 0 || row.How == RelicKindsPlan.KillThenDashes) ToTheirPlaces(caster);
                if (row.How == RelicKindsPlan.Shot) PutAt(foes[0], Middle + 4f * Vector2.right);
                if (i > 0) yield return Wait(0.3f);
                string now = (round++).ToString();
                int casts = _look.Casts.Count;
                Order("go", number, who, relic, How(true), now);
                if (row.How == RelicKindsPlan.ThenKill)
                {
                    yield return Within(RoundSec, () => Cooling(casts) && Look(now) is { } seen && seen.Casts.Count > casts);
                    yield return Wait(0.2f); // on the guest, too, it is on its way back
                    Fell(foes[0], Wizard(caster));
                }
                bool over = false;
                yield return Within(RoundSec, () => over = _look.Round.ToString() == now && !_look.Busy && Look(now) is { Busy: false });
                if (!over && How(true) == RelicKindsPlan.Dashes) _problems.Add(without + $"the dash was not ready again after {RoundSec} s");
                if (most == MostRounds && row.Watch != RelicKindsPlan.Rest && _look.Of(row.Watch) >= row.Least) break;
                // So many casts that two screens with dice of their own would not agree in all of them.
                if (most == MostRounds && row.Watch == RelicKindsPlan.Rest && _look.Casts.Count >= LeastCasts && _plain.TryGetValue(row.Plain + caster, out var plain)
                    && RelicKindsPlan.Unmoved(row, _look, plain) == "") break;
            }
            yield return Wait(AfterSec); // the last word and the last answer
            _here = KindsLook.Read(_look.ToString())!;
            _there = KindsLook.Read(GuestSays()) ?? new KindsLook();
            if (!with) _problems.AddRange(KindsLook.Differences(_here, _there).Select(d => without + d));

            Order("end", number, who, relic, "", "");
            foreach (var foe in foes) Remove(foe);
            foreach (var minion in Minions().ToList()) minion.DestroyMinion();
            yield return Within(ReadySec, () => HostSays("bare") && GuestSays() == "bare");
            yield return Wait(AfterSec);
            // On the guest's screen the recordings compare it (s.Dash.maxCharges).
            if (with && row.Watch == RelicKindsPlan.CastsReady && _plain.TryGetValue(row.Plain + caster, out var before) && Charges(caster) != before.Charges)
                _problems.Add($"without the relic again, the dash holds {Charges(caster)} charges, before it {before.Charges}");
        }

        private KindsLook? Look(string round) => KindsLook.Read(GuestSays()) is { } look && look.Round.ToString() == round ? look : null;

        private bool Cooling(int cast) => _look.Casts.Count > cast && _open.Any(o => o.Cooled);

        private static int Charges(int slot) => Wizard(slot).assignedSkills[DashSlot].cooldownRef.MaxChargeCount;

        private Enemy Foe(string kind, Vector2 from, bool lives)
        {
            var foe = Enemy.Spawn(kind, Middle + Vector2.left + from, Level.levelContainer, false, true, false, true, false);
            if (kind == Pack) HarmlessEnemy.Make(foe); // it does not strike
            if (lives) foe.health.deathProof.AddMod(_survive);
            return foe;
        }

        private static void PutAt(Enemy enemy, Vector2 at)
        {
            var body = enemy.GetComponent<Rigidbody2D>();
            body.position = at;
            body.velocity = Vector2.zero;
        }

        private void Remove(Enemy foe)
        {
            if (foe == null) return;
            foe.health.deathProof.RemoveMod(_survive);
            Fell(foe, null);
        }

        // On the host only, as the last blow of a real fight: the guests hear whose it was.
        private static void Fell(Enemy foe, Player? by)
        {
            if (foe == null) return;
            foe.health.invulnerable = false;
            foe.health.TakeDamage(new AttackInfo
            {
                entity = by, gameObject = by != null ? by.gameObject : null, skillCategory = by != null ? by.skillCategory : "", skillID = by != null ? RelicKindsPlan.Basic : "RelicKindsTest",
                damage = 99999, attackerPosition = foe.transform.position,
            }, by);
        }

        // As RelicSweepProof.Give: beside the wizard, and picked up once the guest has been told of it.
        private IEnumerator Give(string relic, int slot)
        {
            foreach (string id in RelicSweepProof.PartsOf(relic))
            {
                LootManager.DropItem(Wizard(slot).transform.position + 2f * Vector3.up, 1, id, false, 0f);
                var drop = SceneThings.All<ItemDrop>().FirstOrDefault(d => d.itemID == id);
                if (drop != null) yield return Within(ToldSec, () => drop == null || FloorLootSync.HasTold(drop));
                yield return Wait(0.1f);
                if (drop != null) drop.OnInteract(Wizard(slot));
            }
            if (!Wizard(slot).inventory.ContainsItem(relic)) _problems.Add("the wizard does not carry the relic after picking it up");
        }

        // -- Both screens ------------------------------------------------------------------------

        public new void Tick(float now)
        {
            // Nobody walks through the door here, and the boss must not come.
            if (_room == null && SceneManager.GetActiveScene().name == RoomScene) _room = SceneThings.One<BossRoomEventHandler>();
            if (_room != null) _room.GetComponent<Collider2D>().enabled = false;
            base.Tick(now);
        }

        // Slots 0 to 3: the basic arcana, the dash, the arcana of the step, another one.
        private static RunArcana[] Hand(RelicKindsPlan.Row row, Player wizard)
        {
            var hand = wizard.assignedSkills.Select(PlayerConfigSync.ArcanaOf).ToArray();
            hand[BasicSlot] = new RunArcana { Id = RelicKindsPlan.Basic };
            // A relic takes the time off the arcana of the dash's element.
            hand[DashSlot] = new RunArcana { Id = row.How == RelicKindsPlan.ThenDash ? "FireDash" : "Dash" };
            hand[ArcanaSlot] = new RunArcana { Id = RelicKindsPlan.Minion };
            hand[OtherSlot] = new RunArcana { Id = RelicKindsPlan.OtherArcana };
            bool signature = row.How == RelicKindsPlan.Signature;
            hand[SlotOf(row)] = new RunArcana { Id = row.Arcana, Upgraded = signature, Signature = signature };
            return hand;
        }

        private static int SlotOf(RelicKindsPlan.Row row)
        {
            var arcana = Own.skillsDict[row.Arcana];
            return arcana.isBasic ? BasicSlot : arcana.isDash ? DashSlot : ArcanaSlot;
        }

        private static bool HasHand(RelicKindsPlan.Row row, Player wizard)
        {
            var hand = Hand(row, wizard);
            return Enumerable.Range(0, OtherSlot + 1).All(i => PlayerConfigSync.Is(wizard.assignedSkills[i], hand[i]));
        }

        // order: number, stage, row, caster, relic, how, round
        protected override void Obey(string[] order, bool isNew, float now)
        {
            if (Wizard(0) == null || Wizard(Guest) == null) return;
            if (order[1] == Pillars)
            {
                Answer(order, PillarsOf(0) + "," + PillarsOf(Guest));
                return;
            }
            foreach (int slot in new[] { 0, Guest }) Wizard(slot).health.invulnerable = true;
            Listen();
            _row = RelicKindsPlan.Rows[int.Parse(order[2])];
            _caster = int.Parse(order[3]);
            _with = order[4] != Nothing;
            var wizard = Wizard(_caster);
            // As the host's are: the comparison of the screens reads it.
            bool live = order[1] != "end" && (_row.How == RelicKindsPlan.Shot || _row.Arcana == RelicKindsPlan.Minion && _row.How != RelicKindsPlan.MinionKill);
            if (!Test.IsHostRole)
                foreach (var foe in EnemyStateSync.SnapshotIds().Values)
                    if (foe is Knight || foe is Archer) KeepAlive(foe.health, _survive, live);
            if (order[1] == "arm")
            {
                if (isNew) Begin(wizard);
                if (!AllFree || !HasHand(_row, wizard) || _with && !wizard.inventory.ContainsItem(_row.Relic)
                    || _row.How == RelicKindsPlan.Signature && !wizard.overdriveReady) return;
                _arcana = wizard.assignedSkills[SlotOf(_row)];
                wizard.cooldownManager.ResetCooldowns();
                Answer(order, "ready");
                return;
            }
            if (order[1] == "end")
            {
                _goAt = float.PositiveInfinity;
                if (isNew)
                {
                    foreach (int slot in new[] { 0, Guest })
                        for (int again = 0; again < 5 && Wizard(slot).inventory.itemDict.Count > 0; again++) // a set or a group may leave a part behind
                            foreach (string id in Wizard(slot).inventory.itemDict.Keys.ToList()) Wizard(slot).inventory.RemoveItem(id, true, false);
                    if (_resetChance is float had) ResetChance.SetValue(null, had);
                    _resetChance = null;
                }
                if (AllFree) Answer(order, "bare");
                return;
            }
            if (isNew)
            {
                _mode = order[5];
                _look.Round = int.Parse(order[6]);
                _goAt = now;
                if (_mode == RelicKindsPlan.Again) wizard.cooldownManager.ResetCooldowns();
                if (_mode == RelicKindsPlan.Dashes)
                {
                    _look.Casts.Clear(); // those that spent the charge
                    _open.Clear();
                }
                _castsAtGo = _look.Casts.Count;
                _othersAtGo = _others;
            }
            Count(wizard, now);
            if (_with) RaiseChance(wizard);
            _look.Busy = IsBusy(now);
            if (now < _answerAt && !isNew) return;
            _answerAt = now + AnswerSec;
            Answer(order, _look.ToString());
        }

        private void Begin(Player wizard)
        {
            _look = new KindsLook();
            _open.Clear();
            _goAt = float.PositiveInfinity;
            _others = 0;
            _arcana = null;
            _minions.Clear();
            _oldMinions.Clear();
            foreach (var old in Minions()) _oldMinions.Add(old);
            if (_caster != InputCapture.LocalSlot) return;
            PlayerConfigSync.GiveArcana(wizard, Hand(_row!, wizard), PlayerConfigSync.ArcanaOf(wizard.stockSkill));
            PlayerConfigSync.Hurry();
        }

        private static readonly AccessTools.FieldRef<MagicianHat, float> HatChance = AccessTools.FieldRefAccess<MagicianHat, float>("empowerChance");
        private static readonly AccessTools.FieldRef<OnBasicUseItem, float> OnBasicChance = AccessTools.FieldRefAccess<OnBasicUseItem, float>("activationChance");
        private static readonly AccessTools.FieldRef<EleArcanaUnlockCountItem, NumVarStatMod> WaterChance = AccessTools.FieldRefAccess<EleArcanaUnlockCountItem, NumVarStatMod>("chanceMod");
        private static readonly System.Reflection.FieldInfo ResetChance = AccessTools.Field(typeof(ResetCDChance), "resetChance");

        private void RaiseChance(Player wizard)
        {
            if (!wizard.inventory.itemDict.TryGetValue(_row!.Relic, out var relic)) return;
            if (relic is MagicianHat hat) HatChance(hat) = HalfChance; // the set is one too
            else if (relic is OnBasicUseItem onBasic) OnBasicChance(onBasic) = BasicChance;
            else if (relic is WaterArcanaCountItem water) WaterChance(water).modValue = HalfChance;
            else if (relic is ResetCDChance && _resetChance == null)
            {
                _resetChance = (float)ResetChance.GetValue(null);
                ResetChance.SetValue(null, HalfChance);
            }
        }

        private void Listen()
        {
            for (int slot = 0; slot < 2; slot++)
            {
                var wizard = Wizard(slot);
                if (ReferenceEquals(_watched[slot], wizard)) continue;
                _watched[slot] = wizard;
                int mine = slot;
                wizard.skillEnterEventHandlers += arcana => Enters(mine, arcana);
            }
        }

        private void Enters(int slot, Player.SkillState arcana)
        {
            if (_row == null || slot != _caster || _arcana == null || float.IsPositiveInfinity(_goAt)) return;
            if (arcana.isBasic) _look.Swings++;
            if (!ReferenceEquals(arcana, _arcana)) { _others++; return; }
            if (arcana.isBasic) return;
            var cast = new KindsLook.OneCast { Ready = !(arcana is Player.BaseDashState dash) || dash.cooldownReady };
            _look.Casts.Add(cast);
            _open.Clear(); // the one before was ready again, or nobody can tell when it would have been
            _open.Add(new Open { Cast = cast, Since = Time.unscaledTime });
        }

        private static bool IsCooling(Player.SkillState arcana) => arcana.isChargeSkill ? arcana.cooldownRef.ChargesMissing > 0 : !arcana.cooldownRef.Ready;

        private void Count(Player wizard, float now)
        {
            if (_arcana == null) return;
            bool casting = ReferenceEquals(wizard.fsm.currentState, _arcana);
            if (wizard.fsm.currentState is Player.MeleeAttackState swing && swing.isBasic) _look.Combo = Math.Max(_look.Combo, swing.comboCounter);
            float crit = _arcana.skillData.GetValue<float>(StatData.critChStr, -1);
            if (_look.Casts.Count == 0) _plainCrit = crit;
            else if (crit > _plainCrit + 0.5f) _look.CritSec += Time.unscaledDeltaTime;
            foreach (var one in _open.ToList())
            {
                if (casting)
                {
                    one.Cast.Damage = Math.Max(one.Cast.Damage, _arcana.skillData.GetValue<int>(StatData.damageStr, -1));
                    one.Cast.Crit = Math.Max(one.Cast.Crit, crit);
                    one.Cast.Empowered |= _arcana.IsEmpowered;
                }
                // The meter pays for a signature.
                if (_row!.How == RelicKindsPlan.Signature) { if (!casting) _open.Remove(one); continue; }
                bool cooling = IsCooling(_arcana);
                one.Cooled |= cooling && !casting;
                // A relic may have ended it in the moment in which it began.
                if (cooling || casting || !one.Cooled && now - one.Since < AfterSec) continue;
                one.Cast.Rest = now - one.Since;
                _open.Remove(one);
            }
            if (_arcana is Player.UseBuffSkill buff && buff.buffIsActive) _look.Buff += Time.unscaledDeltaTime;
            if (_arcana.isChargeSkill) _look.Charges = Math.Max(_look.Charges, _arcana.cooldownRef.MaxChargeCount);
            _look.Health = wizard.health.CurrentHealthValue;

            var there = Minions().Where(m => !_oldMinions.Contains(m)).ToList();
            _look.Minions = Math.Max(_look.Minions, there.Count);
            foreach (var minion in there)
                if (!_minions.ContainsKey(minion)) _minions[minion] = now;
            foreach (var gone in _minions.Keys.Where(m => !there.Contains(m)).ToList())
            {
                _look.Life = Math.Max(_look.Life, now - _minions[gone]);
                _minions.Remove(gone);
            }
        }

        // Those of wizards that are alive on this screen.
        private static IEnumerable<BasicMinion> Minions() => EnemyStateSync.Puppets.Where(p => p != null && p.Entity != null && p.gameObject.activeInHierarchy)
            .Select(p => p.Entity).OfType<BasicMinion>().Where(m => !m.isEnemy && WizardHelpers.IsOne(m) && m.fsm?.currentStateName != "Dead");

        private bool IsBusy(float now)
        {
            float since = now - _goAt;
            switch (_mode)
            {
                case RelicKindsPlan.Tap: case RelicKindsPlan.TapUntil: case RelicKindsPlan.Hold: return since < HoldSec + AfterSec;
                case RelicKindsPlan.Shot: return since < ShotRoundSec + AfterSec;
                case RelicKindsPlan.Dashes: return KindsLook.DashesGoOn(since, DashTaps * DashEverySec + AfterSec, _open.Count > 0, Charges(_caster));
                case RelicKindsPlan.Again: return _look.Casts.Count == _castsAtGo || !IsFree(Wizard(_caster));
            }
            if (_look.Casts.Count == _castsAtGo || _open.Count > 0) return true;
            if (_mode == RelicKindsPlan.MinionKill) return since < KillSec;
            // The step without a relic serves all rows with this minion.
            return (_row!.Watch == RelicKindsPlan.Life || !_with && _arcana is Player.UseBaseMinion) && (_minions.Count > 0 || _look.Life == 0f)
                || _look.CritSec > 0f && _arcana!.skillData.GetValue<float>(StatData.critChStr, -1) > _plainCrit + 0.5f
                || _arcana is Player.UseBuffSkill buff && buff.buffIsActive;
        }

        // -- The finger of this copy's wizard ------------------------------------------------------

        private InputState Poll()
        {
            var state = new InputState { AimVector = Vector2.right };
            float since = Time.unscaledTime - _goAt;
            string wanted = "";
            if (_row != null && _arcana != null && _caster == InputCapture.LocalSlot && since >= 0f && Own != null) wanted = Wanted(state, since);
            foreach (string button in _down.Where(b => b != wanted).ToList())
            {
                _down.Remove(button);
                state.ReleasedButtons.Add(button);
            }
            if (wanted == "") return state;
            if (_down.Add(wanted)) state.PressedButtons.Add(wanted);
            state.HeldButtons.Add(wanted);
            return state;
        }

        private static string Button(int slot) => "Skill" + slot;
        private static bool Tapped(float since, float every, float held) => since % every < held;

        private string Wanted(InputState state, float since)
        {
            int slot = SlotOf(_row!);
            Vector2 toAndFro = (int)(since / TurnSec) % 2 == 0 ? Vector2.right : Vector2.left; // each stroke is a step
            switch (_mode)
            {
                case RelicKindsPlan.Hold:
                    state.AimVector = toAndFro;
                    return since < HoldSec ? Button(BasicSlot) : "";
                case RelicKindsPlan.Tap: case RelicKindsPlan.TapUntil:
                    state.AimVector = toAndFro;
                    return since < HoldSec && Tapped(since, TapEverySec, TapSec) ? Button(BasicSlot) : "";
                case RelicKindsPlan.Shot:
                    return since < ShotRoundSec && Tapped(since, TapEverySec, TapSec) ? Button(BasicSlot) : "";
                case RelicKindsPlan.Dashes:
                    state.AimVector = state.MoveVector = (int)(since / DashEverySec) % 2 == 0 ? Vector2.right : Vector2.left;
                    if (since < DashTaps * DashEverySec && Tapped(since, DashEverySec, PressSec)) return Button(slot);
                    state.MoveVector = Vector2.zero;
                    return "";
            }
            bool began = _look.Casts.Count > _castsAtGo;
            if (!began)
            {
                if (!Tapped(since, RetrySec, PressSec)) return "";
                if (slot == DashSlot) state.MoveVector = Vector2.right; // a dash goes the way one walks
                return Button(slot);
            }
            int next = _mode == RelicKindsPlan.ThenBasic ? BasicSlot : _mode == RelicKindsPlan.ThenDash ? DashSlot : _mode == RelicKindsPlan.ThenOther ? OtherSlot : -1;
            if (next < 0 || _others > _othersAtGo || !Tapped(since, TapEverySec, TapSec)) return "";
            if (next == DashSlot) state.MoveVector = Vector2.right;
            return Button(next);
        }

        public override Func<IEnumerable<string>> StepNames => () => Mine.SelectMany(row => new[] { 0, Guest }.Select(caster => NameOfStep(row, caster))).Concat(new[] { AtOnce });

        protected override void Judge(bool isHost)
        {
            if (!isHost) return; // the host asks the guest
            int steps = Mine.Sum(row => new[] { 0, Guest }.Count(caster => Test.Wants(NameOfStep(row, caster))));
            if (steps == 0 && Mine.Any()) return; // only strike-at-once was chosen: nothing to sum up
            steps *= Test.Times;
            if (_done == steps && steps > 0) Test.Pass("all-kinds", $"{_done} steps");
            else Test.Fail("all-kinds", $"{_done} steps of {steps}");
        }
    }
}
#endif
