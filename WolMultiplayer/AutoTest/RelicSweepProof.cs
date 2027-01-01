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
    // relics-1 to relics-16 (2 instances each): every relic of the game, once on the host's wizard and once
    // on the guest's. The list is the game's own, so a relic that is missing here does not exist.
    //
    // A step gives each wizard one relic, through the host's pickup of a real drop. A pair or group
    // is made by picking up its parts. Then always the same: cast the four arcana, be hit by an enemy, hit and
    // kill one, heal, gold, platinum, buy, almost die (and die, for the relics that wait for that).
    // What else a relic waits for (RelicSweepPlan.Needs) is brought about for that relic only: another arcana, a relic beside it, a parry, an evaded blow, a shot
    // put out, a cast cut short, overdrive that runs out, a blow that burns or freezes. A moment that never came fails the relic: "proves nothing".
    // Then the relic is taken away. Both screens are compared after the pickup, after the programme and after
    // the removal, by what has changed since before the pickup (WizardLook). After the removal nothing
    // may be left of it.
    // At the end one line per relic: PASS or FAIL relic.<id>. tools/Catalog reads them.
    //
    // The six relics that want seven arcana of one element also get such hands (Hands). Without the fix: let PlayerConfigSync.GiveArcana set
    // the spare arcana after the slots. Expected then: relic.SevenFlush* and relic.PlayerWin fail, no aura with "full" and one with "swapped".
    //
    // relics-floors-1 and -2: the relics that act when a floor is loaded, five or six at a time, through an
    // ordinary floor and a boss level. One line per relic: relic-load.<id>. The second gives each relic to
    // the other wizard.
    //
    // relics-duel-1 to -16: every relic in the duel after a boss, where wizards hit each other with all they
    // carry. Friendly fire as the game switches it on there, but without the boss. Both cast at each other and strike each
    // other; the guest's wizard falls to the host's and gets up as after a duel. Every relic is once with the
    // one who wins and once with the one who falls. One line per relic: relic-duel.<id>.
    //
    // relics-arena: versus, started by the title menu. Nobody may have a relic on either screen, in lobby or arena.
    //
    // An exception fails the relic, not the run: what a screen catches while it follows an order is an
    // "error" in its look. If the programme itself breaks off, the level is loaded again and each relic of
    // the pair is tried alone (Attempt).
    //
    // The players own different amounts of platinum, and to the host the guest's arcana look as if its
    // own save had not unlocked them.
    //
    // The hits on the enemy are made by the test on both screens, as an arcana would strike on both.
    // The removal is done by each screen too: the game has no way to take any relic away that the mod relays.
    [Scenario("relics-1", 1)]
    [Scenario("relics-2", 2)]
    [Scenario("relics-3", 3)]
    [Scenario("relics-4", 4)]
    [Scenario("relics-5", 5)]
    [Scenario("relics-6", 6)]
    [Scenario("relics-7", 7)]
    [Scenario("relics-8", 8)]
    [Scenario("relics-9", 9)]
    [Scenario("relics-10", 10)]
    [Scenario("relics-11", 11)]
    [Scenario("relics-12", 12)]
    [Scenario("relics-13", 13)]
    [Scenario("relics-14", 14)]
    [Scenario("relics-15", 15)]
    [Scenario("relics-16", 16)]
    [Scenario("relics-floors-1", 101)]
    [Scenario("relics-floors-2", 102)]
    [Scenario("relics-duel-1", 201)]
    [Scenario("relics-duel-2", 202)]
    [Scenario("relics-duel-3", 203)]
    [Scenario("relics-duel-4", 204)]
    [Scenario("relics-duel-5", 205)]
    [Scenario("relics-duel-6", 206)]
    [Scenario("relics-duel-7", 207)]
    [Scenario("relics-duel-8", 208)]
    [Scenario("relics-duel-9", 209)]
    [Scenario("relics-duel-10", 210)]
    [Scenario("relics-duel-11", 211)]
    [Scenario("relics-duel-12", 212)]
    [Scenario("relics-duel-13", 213)]
    [Scenario("relics-duel-14", 214)]
    [Scenario("relics-duel-15", 215)]
    [Scenario("relics-duel-16", 216)]
    [Scenario("relics-arena", ArenaPart)]
    internal sealed class RelicSweepProof : SoakSession, IAutoTestScenario
    {
        private const string Scene = "IceBossLevel"; // always the same entrance, and empty
        private const string Filler = "PlayerStart"; // a relic that does nothing: what is bought
        private const string OurHit = "RelicSweep";
        private const int Wizards = 2, FirstFloors = 101, FirstDuel = 201, ArenaPart = 300;
        private const int StartGold = 300, HostPlatinum = 100, GuestPlatinum = 350, Price = 10, TooMuch = 320, SmallHit = 5, Deadly = 9999;
        private const int MostErrors = 20, StackLines = 4, MostBroken = 4;
        private const float SameSec = 0.3f, CompareLimitSec = 4f, StrikeLimitSec = 40f, LookEverySec = 0.15f, FollowLimitSec = 10f;
        private const float DashRoom = 1.5f; // how much further from the edge than where the floor puts them
        private const float HandSec = 0.5f; // the recorder looks at what a relic makes four times a second
        private const float BesideDrop = 2f, LiesSec = 0.1f, ToldSec = 2f; // a relic lies so far from its wizard; the guest is told of it within this
        private const float TapSec = 0.06f, CastEverySec = 0.65f; // just as the sixth shot of the volley is due: the host must fire it too (VolleyShots)

        private const float CastsSec = 4 * CastEverySec + 0.4f; // until the second ball of the ultimate has come, 0.8 s after its cast

        private readonly int _part;
        private readonly StageFile _orders = new StageFile("relics-orders"), _answers = new StageFile("relics-answers");
        private readonly RelicVerdicts _verdicts = new RelicVerdicts();
        private readonly SortedDictionary<string, string> _numbers = new SortedDictionary<string, string>(StringComparer.Ordinal); // and the first relics that changed them
        private List<string> _changed = new List<string>(); // the numbers that differed from before the pickup at the last comparison, alike on both screens
        private readonly List<string> _errors = new List<string>();

        // Both screens.
        private readonly Vector2[] _start = new Vector2[Wizards];
        private readonly RunArcana[][] _arcana = new RunArcana[Wizards][];
        private readonly RunArcana[] _spare = new RunArcana[Wizards];
        private string _lastLook = "";
        private int _order;
        private float _nextRead, _nextLook;
        private Vector2 _aim = Vector2.up;
        private int _castNext = 4;
        private string? _held;
        private float _releaseAt, _castAt;
        private Vector2? _run;                 // the own wizard runs that way
        private int _first = -1, _second = -1; // two buttons of the own wizard, one after the other
        private float _pressedAt, _secondAfter;
        private readonly HashSet<string> _down = new HashSet<string>();
        private ProjectileNegateShield? _shield;

        // Host.
        private string _look = "", _guestLook = "", _base = "", _guestBase = "";
        private int _guestOrder;
        private bool _shelfTried;
        private readonly Moments[] _moments = { new Moments(), new Moments() }; // of each wizard in this step
        private readonly int[] _streak = new int[Wizards]; // enemies it has killed since it was last hurt
        private Action? _unwatch;
        private SortedDictionary<string, string> _hostChange = new SortedDictionary<string, string>(); // at the last comparison
        private int _struck, _strikes; // duel
        private bool _attempting;
        private Exception? _broke; // while waiting
        private string? _failure;  // of the last attempt

        public RelicSweepProof(IScenarioHost test, int part) : base(test, part == ArenaPart, versusMenu: part == ArenaPart)
        {
            _part = part;
            (test.IsHostRole ? _orders : _answers).Clear();
            InputCapture.SetScriptedProvider(Poll);
            Application.logMessageReceived += (text, stack, type) =>
            {
                if (type == LogType.Exception) AddError(text, stack);
            };
        }

        // Names the first places of the stack: one of them is the relic. A relic may break in every frame.
        private void AddError(string text, string stack)
        {
            string error = Short(text, stack);
            if (_errors.Count < MostErrors && !_errors.Contains(error)) _errors.Add(error);
        }

        private static string Short(string text, string stack) => (text + " " + string.Join(" < ",
            stack.Trim().Split('\n').Take(StackLines).Select(l => l.Trim()).ToArray())).Replace('|', '/').Replace('\n', ' ').Replace('\r', ' ');

        private static string Short(Exception thrown)
        {
            var e = thrown.GetBaseException();
            return Short(e.GetType().Name + ": " + e.Message, e.StackTrace ?? "");
        }

        private void Caught(Exception thrown)
        {
            Plugin.Log.LogWarning("[RelicSweep] " + thrown);
            var e = thrown.GetBaseException();
            AddError(e.GetType().Name + ": " + e.Message, e.StackTrace ?? "");
        }

        private bool Duel => _part >= FirstDuel && _part < ArenaPart;

        protected override string? CannotRun => Guests == 1 ? null : "this test needs exactly one guest";

        public new void Tick(float now)
        {
            base.Tick(now);
            if (!ScriptRuns || now < _nextRead || !NetManager.IsConnected) return;
            _nextRead = now + 0.03f;
            if (Test.IsHostRole) ReadAnswer(); else Follow(now);
        }

        // -- Both screens ------------------------------------------------------------------------

        private static Player Wizard(int slot) => GameController.playerScripts[slot];

        private string Look()
        {
            try { _lastLook = WizardLook.Capture(Wizards) + "duel|friendly fire " + GameController.pvp + "\n"; }
            catch (Exception e) { Caught(e); }
            string look = _lastLook;
            for (int slot = 0; slot < Wizards; slot++) look += AuraLine(slot) + "\n";
            foreach (var strikes in RelicStrikes.Strikes) look += $"{strikes.Key} {strikes.Value}\n"; // by chance, but as often on both
            for (int i = 0; i < _errors.Count; i++) look += $"error|{i} {_errors[i]}\n";
            return look;
        }

        private static readonly System.Reflection.FieldInfo AuraIsOn = AccessTools.Field(typeof(NevesAura), "isActive"),
            FlushAura = AccessTools.Field(typeof(SevenFlush), "nevesAura"), WinAura = AccessTools.Field(typeof(PlayerWinItem), "nevesAura");

        // The aura of a relic that wants seven arcana of one element: is it on?
        private static string AuraLine(int slot, bool? wanted = null)
        {
            bool on = wanted ?? Wizard(slot).inventory.itemDict.Values.Any(relic =>
                (relic is SevenFlush ? FlushAura : relic is PlayerWinItem ? WinAura : null)?.GetValue(relic) is NevesAura aura && aura != null && (bool)AuraIsOn.GetValue(aura));
            return $"P{slot}.aura|{(on ? "on" : "off")}";
        }

        // A ready signature runs out on each screen by itself, as in play. Taken from the host's only, a guest's went on for half a second.
        private static void LeaveInMeter(Player wizard, float charge) => wizard.OverdriveProgress = charge;

        private void Execute(string order)
        {
            if (order.StartsWith("reset"))
            {
                _errors.Clear(); // those of the step before are told
                RelicStrikes.Strikes.Clear();
            }
            try { Carry(order); }
            catch (Exception e) { Caught(e); }
        }

        private void Carry(string order)
        {
            string[] words = order.Split(' ');
            switch (words[0])
            {
                case "remember":
                    if (!Enumerable.Range(0, Wizards).All(IsFree)) GameController.PauseAllPlayers(false); // the host's are free
                    for (int slot = 0; slot < Wizards; slot++)
                    {
                        _start[slot] = Wizard(slot).transform.position;
                        if (_arcana[slot] != null) continue; // a level that is loaded again
                        _arcana[slot] = Wizard(slot).assignedSkills.Select(s => PlayerConfigSync.ArcanaOf(s)).ToArray();
                        // The table of kinds says which relics this hand moves.
                        var hand = _arcana[slot].Take(RelicSweepPlan.StartHand.Length).ToArray();
                        string has = string.Join(" ", hand.Select(a => a.Id + (a.Signature && a.Upgraded ? "!+" : "")).ToArray());
                        if (hand.Select(a => a.Id).SequenceEqual(RelicSweepPlan.StartHand) && hand.Last("the last arcana of the hand").Signature && hand.Last("the last arcana of the hand").Upgraded) Test.Pass("hand-" + slot, has);
                        else Test.Fail("hand-" + slot, $"{has}, but coverage/relic-kinds.tsv goes by {string.Join(" ", RelicSweepPlan.StartHand)}, the last one upgraded and the signature");
                        _spare[slot] = PlayerConfigSync.ArcanaOf(Wizard(slot).stockSkill);
                    }
                    // Walking into the boss's room would bring the boss.
                    var room = SceneThings.One<BossRoomEventHandler>();
                    if (room == null) break;
                    if (Duel) room.GetComponent<Collider2D>().enabled = false; // a blow may throw a wizard in there
                    Vector2 away = _start[0] - (Vector2)room.GetComponent<Collider2D>().bounds.center;
                    _aim = Mathf.Abs(away.x) > Mathf.Abs(away.y) ? new Vector2(Mathf.Sign(away.x), 0f) : new Vector2(0f, Mathf.Sign(away.y));
                    // The dash goes that way. From where the floor puts the wizards it ends at the edge of a pit: a tenth of a
                    // unit between two screens decided who fell, and a wizard that falls on the host casts nothing there.
                    for (int slot = 0; slot < Wizards; slot++) _start[slot] -= _aim * DashRoom;
                    break;
                case "reset":
                    TakeRelics();
                    for (int slot = 0; slot < Wizards; slot++)
                    {
                        var wizard = Wizard(slot);
                        PlayerConfigSync.GiveArcana(wizard, _arcana[slot], _spare[slot]);
                        if (Test.IsHostRole && slot > 0)
                            foreach (var arcana in wizard.assignedSkills)
                                if (arcana != null) arcana.isUnlocked = false;
                        wizard.ResetPlayerCooldowns(false);
                        LeaveInMeter(wizard, 0f);
                        if (words.Length > 1) continue; // on a floor they stay where they are
                        wizard.rigidbody2D.position = _start[slot];
                        wizard.rigidbody2D.velocity = Vector2.zero;
                        wizard.transform.position = new Vector3(_start[slot].x, _start[slot].y, wizard.transform.position.z);
                    }
                    if (!Test.IsHostRole) OwnActionPrediction.Forget();
                    Player.goldWallet.balance = StartGold;
                    Player.goldDebtWallet.balance = 0;
                    Player.platWallet.balance = Test.IsHostRole ? HostPlatinum : GuestPlatinum;
                    break;
                case "arcana": // wizard, slot, arcana, and so on; the next reset gives back the ones of the start
                    for (int i = 1; i + 2 < words.Length; i += 3)
                    {
                        var wizard = Wizard(int.Parse(words[i]));
                        var arcana = wizard.assignedSkills.Select(PlayerConfigSync.ArcanaOf).ToArray();
                        arcana[int.Parse(words[i + 1])] = new RunArcana { Id = words[i + 2] };
                        PlayerConfigSync.GiveArcana(wizard, arcana, PlayerConfigSync.ArcanaOf(wizard.stockSkill));
                        var given = wizard.assignedSkills[int.Parse(words[i + 1])];
                        if (given == null) AddError("no such arcana: " + words[i + 2], "");
                        else if (Test.IsHostRole && wizard.playerID > 0) given.isUnlocked = false;
                    }
                    break;
                case "hand": // which one, wizard, element, and so on
                    for (int i = 2; i + 1 < words.Length; i += 2) TakeHand(Wizard(int.Parse(words[i])), words[1], words[i + 1]);
                    break;
                case "cast":
                    // The meter is the host's to give, as in play. Filled on the guest too, that copy was full before the host's news, and the next news emptied it: it looked used, and the
                    // host's flash was missing there (relics-duel-6 at 120 pictures, 2026-12-31_17-59-49, 133.9 s; one in 19). In play nothing but the news fills a guest's (MeterFills.cs).
                    for (int slot = 0; Test.IsHostRole && slot < Wizards; slot++) Wizard(slot).OverdriveProgress = 100f;
                    _castNext = 0;
                    _castAt = 0f;
                    int own = InputCapture.LocalSlot;
                    if (Duel) _aim = ((Vector2)(Wizard(1 - own).transform.position - Wizard(own).transform.position)).normalized;
                    break;
                case "strike": Strike(words, 1, false); break;
                case "kill": Strike(words, Deadly, true); break;
                case "kill-plain": Strike(words, Deadly, false); break;
                case "kill-by-minion": Strike(words, Deadly, true, RelicSweepPlan.MinionArcana); break;
                case "calm": // still burning or slowed by the other wizard
                    for (int slot = 0; slot < Wizards; slot++) Wizard(slot).dotManager.RemoveAll(true);
                    break;
                case "group-immune": // wizard, 1 or 0: the relic that keeps harm away from the whole group, as if it was put on or taken off
                    var immunity = Wizard(int.Parse(words[1])).inventory.itemDict.Values.OfType<PlayerEnemyStatusImmune>().First("a relic against statuses");
                    SetGroupImmune.Invoke(immunity, new object[] { words[2] == "1" });
                    break;
                case "remove": TakeRelics(); break;
                case "run": // wizard, x, y
                    if (int.Parse(words[1]) == InputCapture.LocalSlot) _run = new Vector2(Number(words[2]), Number(words[3]));
                    break;
                case "stand": _run = null; break;
                case "press": // wizard, slot of the arcana, a second slot or -1, how long after the first
                    Wizard(int.Parse(words[1])).ResetPlayerCooldowns(false);
                    if (int.Parse(words[1]) != InputCapture.LocalSlot) break;
                    _first = int.Parse(words[2]);
                    _second = int.Parse(words[3]);
                    _secondAfter = Number(words[4]);
                    _pressedAt = Time.unscaledTime;
                    break;
                case "overdrive":
                    float charge = Number(words[2]);
                    if (charge < 100f) LeaveInMeter(Wizard(int.Parse(words[1])), charge);
                    else if (Test.IsHostRole) Wizard(int.Parse(words[1])).OverdriveProgress = charge; // see "cast"
                    break;
                case "shield": // as the arcana and relics that put shots out make it
                    var behind = Wizard(int.Parse(words[1]));
                    _shield = UnityEngine.Object.Instantiate(ProjectileNegateShield.Prefab, behind.transform.position, Quaternion.identity).GetComponent<ProjectileNegateShield>();
                    _shield.Initialize(behind.skillCategory, behind.hurtBoxTransform);
                    break;
                case "unshield":
                    if (_shield != null) UnityEngine.Object.Destroy(_shield.gameObject);
                    _shield = null;
                    break;
            }
        }

        private static float Number(string text) => float.Parse(text, System.Globalization.CultureInfo.InvariantCulture);
        private static string Text(float number) => number.ToString("F2", System.Globalization.CultureInfo.InvariantCulture);

        private void TakeHand(Player wizard, string hand, string element)
        {
            if (hand == RelicSweepPlan.OwnHand)
            {
                PlayerConfigSync.GiveArcana(wizard, _arcana[wizard.playerID], _spare[wizard.playerID]);
                return;
            }
            var offered = wizard.skillsDict.Values.Where(s => SpellSweepProof.IsOffered(s.skillID)).OrderBy(s => s.skillID, StringComparer.Ordinal).ToList();
            var ofIt = offered.Where(s => s.element.ToString() == element).ToList();
            var rest = ofIt.Where(s => !s.isBasic && !s.isDash).Select(s => s.skillID).ToList();
            string foreign = offered.First(s => !s.isBasic && !s.isDash && s.element.ToString() != element, "an arcana of another element").skillID;
            string[]? seven = RelicSweepPlan.Hand(hand, ofIt.Where(s => s.isBasic).Select(s => s.skillID).ToList(),
                ofIt.Where(s => s.isDash).Select(s => s.skillID).ToList(), rest, foreign);
            if (seven == null) { AddError($"the game has no seven arcana of {element}", ""); return; }
            PlayerConfigSync.GiveArcana(wizard, seven.Take(PlayerConfig.SkillSlots).Select(id => new RunArcana { Id = id }).ToArray(),
                new RunArcana { Id = seven[PlayerConfig.SkillSlots] });
        }

        private void TakeRelics()
        {
            for (int slot = 0; slot < Wizards; slot++)
            {
                var carried = Wizard(slot).inventory;
                // A group that goes may leave a relic behind, and some relics put others in their place.
                for (int round = 0; round < 5 && carried.itemDict.Count > 0; round++)
                    foreach (string id in carried.itemDict.Keys.ToList())
                        try { carried.RemoveItem(id, true, false); }
                        catch (Exception e)
                        {
                            Caught(e);
                            carried.itemDict.Remove(id); // or it would be in the way of all the others
                            Traverse.Create(carried).Field("count").SetValue(carried.itemDict.Count);
                        }
            }
        }

        // One target for each wizard, struck by its first and its third arcana: an enemy's id, "P0" or "P1" for a
        // wizard, "-" for nobody. On the guest a hit has no effect, but its relics notice one on an enemy, as with
        // a real arcana, and one on a wizard is shown at once.
        private static void Strike(string[] words, int damage, bool critical, string? by = null)
        {
            var targets = new Dictionary<string, Entity>();
            foreach (var pair in EnemyStateSync.SnapshotIds())
                if (pair.Value != null) targets[pair.Key.ToString()] = pair.Value;
            for (int slot = 0; slot < Wizards; slot++) targets["P" + slot] = Wizard(slot);
            for (int slot = 0; slot < Wizards; slot++)
            {
                if (!targets.TryGetValue(words[1 + slot], out var target)) continue;
                var wizard = Wizard(slot);
                var arcana = wizard.assignedSkills[critical ? 2 : 0];
                if (target is Player) target.health.invulnerable = false; // after the last hit
                target.health.TakeDamage(new AttackInfo
                {
                    entity = wizard, gameObject = wizard.gameObject, skillCategory = wizard.skillCategory,
                    skillID = by ?? (arcana != null ? arcana.skillID : OurHit), damage = damage,
                    attackerPosition = wizard.transform.position, knockbackVector = Vector2.up,
                    critHitChance = critical ? 1f : 0f, critDmgModifier = 1.5f, showDamageNumber = true,
                }, wizard);
            }
        }

        private InputState Poll()
        {
            var state = new InputState { AimVector = _aim };
            float now = Time.unscaledTime;
            if (_run != null) state.MoveVector = _run.Value;
            if (_first >= 0)
            {
                float since = now - _pressedAt;
                Hold(state, _first, since < TapSec);
                if (_second >= 0) Hold(state, _second, since >= _secondAfter && since < _secondAfter + SecondHeldSec);
                if (since > _secondAfter + SecondHeldSec && _down.Count == 0) _first = _second = -1;
            }
            else if (_held != null)
            {
                if (now < _releaseAt) state.HeldButtons.Add(_held);
                else
                {
                    state.ReleasedButtons.Add(_held);
                    _held = null;
                }
            }
            else if (_castNext < 4 && now >= _castAt)
            {
                _held = "Skill" + _castNext++;
                _castAt = now + CastEverySec;
                _releaseAt = now + TapSec;
                if (_held == "Skill1") state.MoveVector = _aim; // the dash
                state.PressedButtons.Add(_held);
                state.HeldButtons.Add(_held);
            }
            return state;
        }

        private void Hold(InputState state, int slot, bool down)
        {
            string button = "Skill" + slot;
            if (down)
            {
                if (_down.Add(button)) state.PressedButtons.Add(button);
                state.HeldButtons.Add(button);
                if (slot == 1) state.MoveVector = _aim; // the dash
            }
            else if (_down.Remove(button)) state.ReleasedButtons.Add(button);
        }

        // -- Guest -------------------------------------------------------------------------------

        private void Follow(float now)
        {
            string text = _orders.Read();
            int bar = text.IndexOf('|');
            if (bar > 0 && int.TryParse(text.Substring(0, bar), out int number) && number > _order)
            {
                _order = number;
                Execute(text.Substring(bar + 1));
                _nextLook = 0f;
            }
            if (_order == 0 || now < _nextLook || LoadingScreen.loading || Wizard(0) == null || Wizard(1) == null) return;
            _nextLook = now + LookEverySec;
            // The first line says after which order this is, the last that nothing is missing.
            _answers.Write(_order + "\n" + Look() + "end");
        }

        // -- Host --------------------------------------------------------------------------------

        private void ReadAnswer()
        {
            string text = _answers.Read();
            int line = text.IndexOf('\n');
            if (line < 0 || !text.EndsWith("\nend") || !int.TryParse(text.Substring(0, line), out int number)) return;
            _guestOrder = number;
            _guestLook = text.Substring(line + 1, text.Length - line - 4);
        }

        private IEnumerator Order(string order)
        {
            _orders.Write(++_order + "|" + order);
            Execute(order);
            yield return Until("guest-follows-" + order.Split(' ')[0], FollowLimitSec, () => _guestOrder == _order);
        }

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            foreach (string id in RelicSweepPlan.NamedByHand().Concat(new[] { Filler }))
                if (!LootManager.completeItemDict.ContainsKey(id)) Test.Fail("known-to-the-game", id);
            foreach (string id in LootManager.completeItemDict.Keys)
                if (RelicSweepPlan.NeededBy(id).Count == 0 && RelicSweepPlan.NotHere(id) == "") Test.Fail("moment-known", $"{id}: neither RelicSweepPlan.Needs nor Elsewhere says what it waits for");
            if (_part == ArenaPart)
            {
                yield return NoRelicsInTheArena();
                yield break;
            }
            yield return Enter(Scene);
            if (_part >= FirstFloors && !Duel) yield return Floors(_part - FirstFloors);
            else yield return Sweep();
        }

        private IEnumerator Enter(string scene)
        {
            // The wizards are only let go when the scene is another one than before (SoakSession.Unpause).
            if (SceneManager.GetActiveScene().name == scene) yield return Load(ScenarioGates.HubScene);
            yield return Load(scene);
            float letGo = Time.unscaledTime + 8f; // SoakSession does it only once for a scene
            yield return Until("wizards-free", 30f, () =>
            {
                if (Enumerable.Range(0, Wizards).All(IsFree)) return true;
                if (Time.unscaledTime < letGo) return false;
                letGo += 8f;
                GameController.PauseAllPlayers(false);
                return false;
            });
            yield return Order("remember");
        }

        private static bool IsFree(int slot)
        {
            var wizard = Wizard(slot);
            return wizard != null && wizard.fsm != null && wizard.fsm.currentState != null && wizard.fsm.currentStateName != "Paused";
        }

        // -- An attempt that may break off ---------------------------------------------------------

        // Runs the script like SoakSession, but what goes wrong in it ends only this script and is in _failure.
        private IEnumerator Attempt(IEnumerator script)
        {
            _failure = null;
            _broke = null;
            var open = new Stack<IEnumerator>();
            open.Push(script);
            while (open.Count > 0)
            {
                object? next = null;
                bool more = false;
                _attempting = true;
                try
                {
                    if (_broke != null) throw _broke;
                    more = open.Peek().MoveNext();
                    if (more) next = open.Peek().Current;
                }
                catch (Exception e)
                {
                    Plugin.Log.LogWarning("[RelicSweep] " + e);
                    _failure = Short(e);
                }
                finally { _attempting = false; }
                if (_failure != null) break;
                if (!more) open.Pop();
                else if (next is IEnumerator inner) open.Push(inner);
                else yield return next;
            }
            if (_failure == null) yield break;
            _broke = null;
            Test.Note("broke-off", _failure);
        }

        // Within an attempt a wait that takes too long, or whose question throws, breaks off only the attempt.
        private new object Until(string name, float timeoutSec, Func<bool> done)
        {
            if (!_attempting) return SoakSession.Until(name, timeoutSec, done);
            float limit = Time.unscaledTime + timeoutSec;
            return SoakSession.Until(name, timeoutSec + 5f, () =>
            {
                try
                {
                    if (done()) return true;
                    if (Time.unscaledTime < limit) return false;
                    _broke = new TimeoutException($"{name} not reached within {timeoutSec:F0} s");
                }
                catch (Exception e) { _broke = e; }
                return true;
            });
        }

        // Everything new, and the next reset takes the relics.
        private IEnumerator Recover()
        {
            if (GameController.pvp) GameController.TogglePvpMode(false);
            yield return Enter(Scene);
        }

        private IEnumerator Sweep()
        {
            foreach (string[] entry in Duel ? RelicSweepPlan.NoDuel.Concat(RelicSweepPlan.NotUsable) : RelicSweepPlan.NotUsable)
                Test.Note("not-usable", $"{entry[0]}: {entry[1]}");
            var all = LootManager.completeItemDict.Keys;
            var relics = Duel ? RelicSweepPlan.DuelPart(all, _part - FirstDuel + 1) : RelicSweepPlan.Part(all, _part);
            Test.Note("relics", $"{relics.Count} of {LootManager.completeItemDict.Count}: {string.Join(" ", relics.ToArray())}");
            int broken = 0;
            for (int step = 0; step < relics.Count; step++)
            {
                var pair = new[] { relics[step], relics[RelicSweepPlan.Partner(step, relics.Count)] };
                yield return Attempt(Try(pair));
                if (_failure == null) continue;
                string together = _failure;
                yield return Recover();
                if (++broken > MostBroken)
                {
                    Test.Fail("programme", $"broke off for {broken} pairs, last {pair[0]} and {pair[1]}: {together}; the rest is not tried");
                    break;
                }
                bool alone = false;
                for (int slot = 0; slot < Wizards; slot++)
                {
                    var one = new[] { Filler, Filler };
                    one[slot] = pair[slot];
                    yield return Attempt(Try(one));
                    if (_failure == null) continue;
                    alone = true;
                    _verdicts.Problem(pair[slot], "the programme broke off: " + _failure);
                    yield return Recover();
                }
                if (alone) continue;
                for (int slot = 0; slot < Wizards; slot++)
                    _verdicts.Problem(pair[slot], $"the programme broke off, but only together with {pair[1 - slot]}: {together}");
            }
            foreach (var verdict in _verdicts.Result(relics, Wizards)) Tell((Duel ? "relic-duel." : "relic.") + verdict.Key, verdict.Key, verdict.Value);
            TellNumbers();
        }

        private void Tell(string check, string relic, string problems)
        {
            if (problems.Length > 0) { Test.Fail(check, problems); return; }
            string design = string.Join("; ", RelicSweepPlan.ByDesign.Where(d => d[0] == relic).Select(d => $"{d[1]} not compared: {d[2]}").ToArray());
            string elsewhere = check.StartsWith("relic.") ? RelicSweepPlan.NotHere(relic) : "";
            Test.Pass(check, (design.Length > 0 ? design : "the same on both screens") + (elsewhere.Length > 0 ? $" in its pickup, its numbers and its removal; {elsewhere}" : ""));
        }

        private IEnumerator Try(string[] relics)
        {
            float began = Time.unscaledTime;
            yield return Prepare("reset", Duel ? "" : RelicSweepPlan.ArcanaOrder(relics));
            var given = Enumerable.Range(0, Wizards).Select(slot => new[] { relics[slot] }).ToArray();

            for (int slot = 0; slot < Wizards; slot++) yield return Give(slot, relics[slot]);
            yield return Compare("after the pickup", given, false);
            Watch();
            foreach (int slot in new[] { 0, 1 })
            {
                if (ChangesANumber(slot)) _moments[slot].Saw(RelicSweepPlan.Number);
                if (Wizard(slot).inventory.ContainsItem(relics[slot]) && RunRestore.PartsOf(Wizard(slot).inventory.itemDict[relics[slot]]) != null) _moments[slot].Saw(RelicSweepPlan.Grouped);
            }
            if (!Duel)
                foreach (string relic in relics)
                {
                    string? number = RelicSweepPlan.NumberMissing(relic, _changed);
                    if (number != null) _verdicts.Problem(relic, $"{number} did not change alike on both screens");
                }

            if (!Duel)
            {
                yield return Hands(relics, given);
                foreach (int slot in new[] { 0, 1 })
                {
                    yield return GiveFellow(slot, relics[slot], given);
                    yield return SwapArcana(slot, relics[slot], given);
                }
            }

            if (Duel) yield return FightEachOther(relics);
            else yield return Programme(relics);
            yield return Compare("after the programme", given, false);
            _unwatch?.Invoke();
            foreach (int slot in new[] { 0, 1 })
                if (!Duel && _moments[slot].NeverCame(RelicSweepPlan.NeededHere(relics[slot])) is string nothing) _verdicts.Problem(relics[slot], $"P{slot}: {nothing}");

            foreach (int slot in new[] { 0, 1 })
                if (Wizard(slot).IsDead && (Duel || !RelicSweepPlan.Lethal.Contains(relics[slot])))
                    _verdicts.Problem(relics[slot], $"P{slot} died in the programme, so not everything was tried");
            if (Duel) GameController.TogglePvpMode(false);
            yield return Order("remove");
            yield return Compare("after the removal", given, true);

            foreach (int slot in new[] { 0, 1 }) _verdicts.Tried(relics[slot], slot);
            Test.Note("step", $"P0 {relics[0]}, P1 {relics[1]}: {Time.unscaledTime - began:F1} s; tried: P0 {_moments[0].Tried}; P1 {_moments[1].Tried}");
            if (Enumerable.Range(0, Wizards).Any(slot => Wizard(slot).IsDead)) yield return Enter(Scene);
        }

        // Counts on the host what happens to each wizard until the programme is over (RelicSweepPlan.Needs).
        private void Watch()
        {
            _unwatch?.Invoke(); // of a step that broke off
            foreach (int slot in new[] { 0, 1 })
            {
                var wizard = Wizard(slot);
                var seen = _moments[slot] = new Moments();
                _streak[slot] = 0;
                Player.AbsEnemyKillEventHandler kill = (enemy, blow) =>
                {
                    seen.Saw(RelicSweepPlan.Kill);
                    if (++_streak[slot] == RelicSweepPlan.StreakKills) seen.Saw(RelicSweepPlan.Streak);
                    if (enemy != null && enemy.fsm != null && enemy.fsm.previousStateName.Contains("Fall")) seen.Saw(RelicSweepPlan.PitKill);
                    if (blow?.skillID != null && wizard.skillsDict.TryGetValue(blow.skillID, out var arcana) && arcana.isSummonSkill) seen.Saw(RelicSweepPlan.SummonKill);
                };
                Health.OnTakeDamageHandler hurt = (blow, by) =>
                {
                    seen.Saw(RelicSweepPlan.Hurt);
                    _streak[slot] = 0;
                };
                Health.HealEventHandler heal = (value, over) => seen.Saw(RelicSweepPlan.Healed);
                Player.SkillEventHandler cast = arcana => seen.Saw(RelicSweepPlan.Cast);
                Player.AssignSkillSlotEventHandler swap = (arcana, place) => seen.Saw(RelicSweepPlan.Swap);
                Player.SkillCancelEventHandler fromBasic = (arcana, before) => seen.Saw(RelicSweepPlan.FromBasic), toDash = (arcana, before) => seen.Saw(RelicSweepPlan.ToDash);
                Player.OverdriveEvent overdrive = (ready, timedOut) =>
                {
                    if (ready) seen.Saw(RelicSweepPlan.Overdrive);
                    else if (timedOut) seen.Saw(RelicSweepPlan.TimedOut);
                };
                Player.ParryEventHandler parry = (blow, way) => seen.Saw(RelicSweepPlan.Parry);
                Health.EvadeEventHandler evade = () => seen.Saw(wizard.fsm.currentState is Player.BaseDashState ? RelicSweepPlan.DashEvade : RelicSweepPlan.Evade);
                Enemy.EnemySpawnEventHandler appears = enemy => seen.Saw(RelicSweepPlan.Appears);
                Projectile.ProjectileShootEvent shot = one =>
                {
                    if (one.parentEntity == wizard) seen.Saw(RelicSweepPlan.Shot);
                    else if (one.parentEntity is Enemy) seen.Saw(RelicSweepPlan.EnemyShot);
                };
                NegateProjectiles.GlobalNegateEventHandler putOut = (by, touched, one, category) => { if (category == wizard.skillCategory) seen.Saw(RelicSweepPlan.PutOut); };
                NegateProjectiles.GlobalReflectEventHandler thrownBack = (by, touched, one, category) => { if (category == wizard.skillCategory) seen.Saw(RelicSweepPlan.PutOut); };
                Attack.CritEventHandler crit = (blow, by, whom) => { if (by == wizard) seen.Saw(RelicSweepPlan.Crit); };
                wizard.absEnemyKillEventHandlers += kill;
                wizard.health.takeDamageActualHandlers += hurt;
                wizard.health.healEventHandlers += heal;
                wizard.skillEnterEventHandlers += cast;
                Attack.globalCritEventHandlers += crit;
                wizard.assignSkillSlotEventHandlers += swap;
                wizard.cancelFromBasicEventHandlers += fromBasic;
                wizard.cancelToDashEventHandlers += toDash;
                wizard.overdriveEventHandlers += overdrive;
                wizard.parryEventHandlers += parry;
                wizard.health.evadeEventHandlers += evade;
                Enemy.enemySpawnEventHandlers += appears;
                Projectile.projectileShootEvent += shot;
                NegateProjectiles.globalNegateEventHandlers += putOut;
                NegateProjectiles.globalReflectEventHandlers += thrownBack;
                _unwatch += () =>
                {
                    Attack.globalCritEventHandlers -= crit;
                    Enemy.enemySpawnEventHandlers -= appears;
                    Projectile.projectileShootEvent -= shot;
                    NegateProjectiles.globalNegateEventHandlers -= putOut;
                    NegateProjectiles.globalReflectEventHandlers -= thrownBack;
                    if (wizard == null) return; // a level that is gone
                    wizard.absEnemyKillEventHandlers -= kill;
                    wizard.health.takeDamageActualHandlers -= hurt;
                    wizard.health.healEventHandlers -= heal;
                    wizard.skillEnterEventHandlers -= cast;
                    wizard.assignSkillSlotEventHandlers -= swap;
                    wizard.cancelFromBasicEventHandlers -= fromBasic;
                    wizard.cancelToDashEventHandlers -= toDash;
                    wizard.overdriveEventHandlers -= overdrive;
                    wizard.parryEventHandlers -= parry;
                    wizard.health.evadeEventHandlers -= evade;
                };
            }
            _unwatch += () => _unwatch = null;
        }

        private bool Lacks(int slot, string relic, string moment) => RelicSweepPlan.NeededBy(relic).Contains(moment) && _moments[slot].Of(moment) == 0;

        // See RelicSweepPlan.NeedsHand. Nothing is cast with these arcana. After each hand both screens must agree in everything, and the
        // aura that comes with seven of one element must be there with the first one only.
        private IEnumerator Hands(string[] relics, string[][] given)
        {
            string who = string.Join("", Enumerable.Range(0, Wizards).Where(slot => RelicSweepPlan.ElementFor(relics[slot]) != null)
                .Select(slot => $" {slot} {RelicSweepPlan.ElementFor(relics[slot])}").ToArray());
            if (who.Length == 0) yield break;
            foreach (string hand in new[] { RelicSweepPlan.FullHand, RelicSweepPlan.SixHand, RelicSweepPlan.SwappedHand, RelicSweepPlan.OwnHand })
            {
                yield return Order($"hand {hand}{who}");
                yield return Wait(HandSec);
                yield return Compare($"with the hand \"{hand}\"", given, false);
                for (int slot = 0; slot < Wizards; slot++)
                {
                    if (RelicSweepPlan.ElementFor(relics[slot]) == null) continue;
                    string wanted = AuraLine(slot, hand == RelicSweepPlan.FullHand);
                    if (!_look.Contains(wanted)) _verdicts.Problem(relics[slot], $"with the hand \"{hand}\" the host does not show {wanted}");
                    if (!_guestLook.Contains(wanted)) _verdicts.Problem(relics[slot], $"with the hand \"{hand}\" the guest does not show {wanted}");
                }
            }
        }

        private IEnumerator Programme(string[] relics)
        {
            yield return Order("cast");
            yield return Wait(CastsSec);
            yield return Fight();
            foreach (int slot in new[] { 0, 1 })
            {
                yield return KillsFor(slot, relics[slot]);
                yield return MomentsFor(slot, relics[slot]);
            }
            foreach (int slot in new[] { 0, 1 })
                if (RelicSweepPlan.StrikesNearby.Contains(relics[slot])) yield return StrikeNearby(slot, relics[slot]);
            for (int slot = 0; slot < Wizards; slot++)
            {
                Reward(Wizard(slot));
                foreach (var seen in _moments) // one purse for all
                {
                    seen.Saw(RelicSweepPlan.Gold);
                    seen.Saw(RelicSweepPlan.Platinum);
                }
                yield return Buy(Wizard(slot), RelicSweepPlan.ShortOfGold.Contains(relics[slot]) ? TooMuch : Price);
            }
            foreach (int slot in new[] { 0, 1 })
            {
                var wizard = Wizard(slot);
                wizard.health.CurrentHealthValue = Mathf.Max(2, Mathf.CeilToInt(LowHealth * wizard.health.healthStat.ModifiedValue));
                _moments[slot].Saw(RelicSweepPlan.Low);
                yield return Wait(0.1f);
                Hurt(wizard, null, 1);
                // A shield, the moment after a blow or LimitedGuard kept both from it. That relic keeps off the blows of five times two seconds and is gone then, on
                // every screen: blows until one hurts also see to that (relics-15 2026-12-28_20-11-23: three blows, none hurt).
                for (int i = 0; i <= RelicSweepPlan.GuardedTimes && Lacks(slot, relics[slot], RelicSweepPlan.Hurt); i++)
                {
                    yield return Wait(i == 0 ? 1f : RelicSweepPlan.GuardedSec);
                    wizard.health.CurrentShieldValue = 0;
                    Hurt(wizard, null, 1);
                }
            }
            foreach (int slot in new[] { 0, 1 })
            {
                if (!RelicSweepPlan.Lethal.Contains(relics[slot])) continue;
                Hurt(Wizard(slot), null, Deadly);
                _moments[slot].Saw(RelicSweepPlan.Deadly);
                yield return Wait(3f);
            }
        }

        // The duel as BossDuel holds it, without its countdown. What the relics do to the damage is not foreseen
        // here, so whoever falls early gets up again before the next blow.
        private IEnumerator FightEachOther(string[] relics)
        {
            GameController.TogglePvpMode(true);
            yield return Until("guest-has-friendly-fire", FollowLimitSec, () => _guestLook.Contains("duel|friendly fire True"));
            yield return Order("cast");
            yield return Wait(CastsSec);
            foreach (string blow in new[] { "strike P1 -", "strike - P0" })
            {
                yield return GetUp();
                yield return Stand();
                foreach (int slot in new[] { 0, 1 }) Heal(Wizard(slot));
                var target = Wizard(blow.EndsWith("P0") ? 0 : 1);
                var before = target.health.lastAttack;
                yield return Order(blow);
                _strikes++;
                if (!ReferenceEquals(target.health.lastAttack, before)) _struck++;
                yield return Wait(0.3f);
            }
            yield return GetUp();
            yield return Stand();
            int full = (int)Wizard(1).health.healthStat.ModifiedValue;
            int? takes = RelicSweepPlan.DeadlyBlowTakes(relics[0], relics[1], full);
            if (takes == null)
                // A relic may take a blow or two.
                for (int blow = 0; blow < 3 && !Wizard(1).IsDead; blow++)
                {
                    yield return Order("kill P1 -");
                    yield return Wait(0.3f);
                }
            else
            {
                Heal(Wizard(1));
                // One that no critical blow hits falls by one that is not critical.
                int needed = takes > 0 ? (full + takes.Value - 1) / takes.Value : 1;
                for (int blow = 1; blow <= needed && !Wizard(1).IsDead; blow++)
                {
                    yield return Stand();
                    int before = Wizard(1).health.CurrentHealthValue;
                    yield return Order("kill P1 -");
                    int due = Mathf.Max(0, before - takes.Value);
                    int left = Wizard(1).IsDead ? 0 : Wizard(1).health.CurrentHealthValue;
                    if (left != due) _verdicts.SharedProblem(relics[0], relics[1], "blow", $"deadly blow {blow} left {left} of {before} health, not {due}");
                    yield return Until("guest-shows-the-health", FollowLimitSec, () => _guestLook.Contains($"P1.hp|{(Wizard(1).IsDead ? "dead" : Wizard(1).health.CurrentHealthValue.ToString())}\n"));
                }
                if (takes == 0) yield return Order("kill-plain P1 -");
            }
            if (!Wizard(1).IsDead) _verdicts.SharedProblem(relics[0], relics[1], "fall", "the guest's wizard survives its deadly blows");
            else yield return Until("guest-shows-the-fall", FollowLimitSec, () => _guestLook.Contains("P1.hp|dead"));
            yield return Wait(1f);
            yield return GetUp();
            yield return Order("calm");
        }

        // A blow may throw a wizard into the pit beside them. No attack of the game reaches one that falls, but these
        // blows would: the fall began anew each time, and one killed there is dead only when it has fallen.
        private IEnumerator Stand()
        {
            float since = Time.unscaledTime;
            yield return Until("both-standing", FollowLimitSec, () =>
            {
                if (!Enumerable.Range(0, Wizards).All(slot => Stands(Wizard(slot)))) since = Time.unscaledTime;
                return Time.unscaledTime - since >= SameSec; // the guest shows it by then
            });
        }

        private static bool Stands(Player wizard) => wizard.fsm.currentStateName == "Idle" || wizard.fsm.currentStateName == "Run";

        // As BossDuel.RestoreWizards.
        private IEnumerator GetUp()
        {
            if (Enumerable.Range(0, Wizards).All(slot => !Wizard(slot).IsDead)) yield break;
            foreach (int slot in new[] { 0, 1 })
                if (Wizard(slot).IsDead) Wizard(slot).ResetPlayer(false, false, true, true, 0.15f);
            yield return Until("both-up", FollowLimitSec, () => !_guestLook.Contains(".hp|dead"));
        }

        // Versus is started by the title menu: the wizards are made in its lobby, where the game gives them no
        // relic (Player.Start, and the loadout screen), and nothing but arcana drops in the arena. Not even the
        // starting relic, which every wizard of an adventure carries, may be there.
        private IEnumerator NoRelicsInTheArena()
        {
            yield return NoRelics("lobby");
            yield return Load(Arena.Scene);
            yield return Until("bell", 60f, () => Arena.RoundFresh(Party()));
            yield return NoRelics("arena");
        }

        private IEnumerator NoRelics(string where)
        {
            yield return Order("look");
            string host = Look();
            foreach (int slot in new[] { 0, 1 })
            {
                string check = $"no-relics-{where}-P{slot}", section = $"P{slot}.relics|", wizard = $"P{slot}.";
                string found = host.Contains(section) ? "on the host's screen" : _guestLook.Contains(section) ? "on the guest's screen" : "";
                if (!host.Contains(wizard) || !_guestLook.Contains(wizard)) Test.Fail(check, "the wizard was not looked at on both screens");
                else if (found.Length > 0) Test.Fail(check, "it has a relic " + found);
                else Test.Pass(check, "none on either screen");
            }
        }

        // As before every step: no relics, no enemies, nothing on the floor, full health, the same purse.
        private IEnumerator Prepare(string reset, string arcana = "")
        {
            if (reset == "reset") KillAll();
            yield return Order(reset);
            if (arcana.Length > 0) yield return Order(arcana);
            CleanFloor();
            foreach (int slot in new[] { 0, 1 }) Heal(Wizard(slot));
            // A coin or a last hit may still be on its way: wait until both screens stand still.
            float since = Time.unscaledTime, limit = since + 3f;
            yield return Until("quiet", 6f, () =>
            {
                string now = Look();
                if (now != _look || _guestLook != _guestBase) { _look = now; _guestBase = _guestLook; since = Time.unscaledTime; }
                return Time.unscaledTime - since > 2f * SameSec || Time.unscaledTime > limit;
            });
            _base = _look;
        }

        private static void Heal(Player wizard)
        {
            if (wizard.IsDead) return;
            wizard.health.CurrentHealthValue = (int)wizard.health.healthStat.ModifiedValue;
            wizard.health.CurrentShieldValue = 0;
        }

        private static void KillAll()
        {
            foreach (var enemy in LivingEnemies().ToList()) enemy.health.TakeDamage(new AttackInfo { skillID = OurHit, damage = 99999 });
        }

        private static void CleanFloor()
        {
            foreach (var item in SceneThings.All<PickupItem>()) item.Disable();
            foreach (var shelf in SceneThings.All<StoreItem>()) UnityEngine.Object.Destroy(shelf.gameObject);
        }

        // -- The programme -----------------------------------------------------------------------

        // The real drop, and the wizard picks it up. A pair or group appears once its parts are there.
        // It lies beside the wizard, out of its touch: on top of it, the game takes it in the physics step in which it was made, before a
        // guest can be told of it, and a cursed one's glow shows on the host's screen only (relics-duel-1 2026-12-27 23-39-39, 73.9 s).
        private IEnumerator Give(int slot, string relic)
        {
            var wizard = Wizard(slot);
            foreach (string id in PartsOf(relic))
            {
                LootManager.DropItem(wizard.transform.position + new Vector3(slot == 0 ? -BesideDrop : BesideDrop, 0f, 0f), 1, id, false, 0f);
                var drop = SceneThings.All<ItemDrop>().FirstOrDefault(d => d.itemID == id);
                if (drop == null) { _verdicts.Problem(relic, $"no drop of {id}"); continue; }
                float until = Time.unscaledTime + ToldSec;
                while (drop != null && !FloorLootSync.HasTold(drop) && Time.unscaledTime < until) yield return null;
                if (drop == null || !FloorLootSync.HasTold(drop))
                {
                    _verdicts.Problem(relic, $"the drop of {id} was gone or never told to the guest before it was picked up");
                    if (drop == null) continue;
                }
                // The guest draws it in its next frame. News of the pickup in the same one leaves nothing to see (relics-duel-4 2026-12-28 00-37-28, 47.6 s).
                yield return Wait(LiesSec);
                if (drop == null) { _verdicts.Problem(relic, $"the drop of {id} was gone before it was picked up"); continue; }
                drop.OnInteract(wizard);
            }
            if (!Carries(wizard, relic))
                _verdicts.Problem(relic, $"P{slot} does not carry it after picking up {string.Join(" and ", PartsOf(relic).ToArray())}");
        }

        private static bool Carries(Player wizard, string relic) => wizard.inventory.itemDict.Values.Any(r =>
            r.ID == relic || (RunRestore.PartsOf(r) != null && RunRestore.PartsOf(r)!.ContainsItem(relic)));

        // Down to the relics that lie on a floor.
        internal static List<string> PartsOf(string relic)
        {
            if (ItemRecipe.recipes.TryGetValue(relic, out string[] parts)) return parts.SelectMany(PartsOf).ToList();
            if (GroupItemManager.groupsDict.TryGetValue(relic, out var members)) return members.Take(2).SelectMany(PartsOf).ToList();
            return new List<string> { relic };
        }

        // An enemy that cannot die stands beside the wizard until its relic has struck, on the host and then on the guest.
        private IEnumerator StrikeNearby(int slot, string relic)
        {
            string struck = $"P{slot}.strikes|";
            var enemy = SpawnAgainst(slot, "Knight", 2f);
            float next = Time.unscaledTime + 0.5f;
            yield return Until("strikes-" + relic, StrikeLimitSec, () =>
            {
                foreach (int s in new[] { 0, 1 }) Heal(Wizard(s));
                if (Time.unscaledTime >= next)
                {
                    next = Time.unscaledTime + 0.3f;
                    enemy.health.CurrentHealthValue = (int)enemy.health.healthStat.ModifiedValue;
                    if (relic == RelicSweepPlan.BurstRelic) Burn(enemy, Wizard(slot));
                    if (relic == RelicSweepPlan.CharmRelic || relic == RelicSweepPlan.PillarRelic) Wizard(slot).health.TakeDamage(BlowOf(enemy), enemy);
                }
                return RelicStrikes.Strikes.Keys.Any(key => key.StartsWith(struck)) && _guestLook.Contains(struck);
            });
            _moments[slot].Saw(RelicSweepPlan.Strike);
            KillAll();
            yield return Wait(0.3f);
        }

        private static AttackInfo BlowOf(Enemy enemy) => new AttackInfo
        {
            entity = enemy, gameObject = enemy.gameObject, skillCategory = enemy.skillCategory, skillID = OurHit, damage = 1,
            attackerPosition = enemy.transform.position,
        };

        private static void Burn(Enemy enemy, Player by) => enemy.health.TakeDamage(new AttackInfo
        {
            entity = by, gameObject = by.gameObject, skillCategory = by.skillCategory, skillID = OurHit, damage = 1,
            attackerPosition = by.transform.position, elementType = ElementType.Fire, burnChance = 1f, burnLevel = 1,
        }, by);

        // Beside the wizard, on its own side of the two, with no pit or wall between them, around them or behind. The room's pits lie elsewhere in every run: in 6 of 14
        // kept runs of 27 and 28 December about half of the knights fell into one before the wizard's blow, and nothing told of it.
        private Vector3 KnightPlace(int slot, float away)
        {
            Vector2 from = _start[slot], side = slot == 0 ? Vector2.left : Vector2.right;
            foreach (float room in new[] { 1f, 0.5f })
                for (int turn = 0; turn <= 90; turn += 15)
                    foreach (int sign in new[] { 1, -1 })
                    {
                        Vector2 way = Quaternion.Euler(0f, 0f, sign * turn) * side;
                        if (Physics2D.CircleCast(from, room, way, away + 1f, ChaosCollisions.layerAll).collider == null) return from + away * way;
                    }
            Test.Note("knight-place", $"no free ground beside P{slot} at {from}");
            return from + away * side;
        }

        // An enemy goes for whom it stands nearest to. With pits around the wizard an archer came to stand nearer to the other one, who took all ten arrows
        // (relics-10 2026-12-28_19-46-49). So both stand at their places, and this enemy knows only the one.
        private Enemy SpawnAgainst(int slot, string kind, float away)
        {
            for (int s = 0; s < Wizards; s++) HostPlaces.Put(Wizard(s), _start[s]);
            var enemy = Enemy.Spawn(kind, KnightPlace(slot, away), Level.levelContainer, false, true, false, false, false);
            enemy.targetGroup = new List<GameObject> { Wizard(slot).gameObject };
            return enemy;
        }

        // The wizard's blow has to be what kills it.
        private void MustStand(List<Enemy> knights, string before)
        {
            for (int slot = 0; slot < knights.Count; slot++)
                if (knights[slot] != null && knights[slot].fsm != null && (knights[slot].fsm.currentStateName == "Fall" || knights[slot].fsm.previousStateName == "Fall"))
                    AddError($"the knight of P{slot} fell into a pit at {(Vector2)knights[slot].transform.position} before {before}", "");
        }

        private IEnumerator Fight()
        {
            var enemies = new List<Enemy>();
            for (int slot = 0; slot < Wizards; slot++)
                enemies.Add(Enemy.Spawn("Knight", KnightPlace(slot, 3f),
                    Level.levelContainer, false, true, false, false, false));
            yield return Wait(0.2f); // Enemy.Start sets the health
            var netIds = enemies.Select(e => e != null && e.GetComponent<EnemyNetId>() != null ? e.GetComponent<EnemyNetId>().Id : -1).ToList();
            string ids = string.Join(" ", netIds.Select(id => id.ToString()).ToArray());
            yield return Until("guest-shows-enemies", FollowLimitSec, () =>
                EveryGuest(g => Enumerable.Range(0, enemies.Count).All(i =>
                    enemies[i] == null || enemies[i].health.CurrentHealthValue <= 0 || g.World.Enemies.ContainsKey(netIds[i])))); // a relic may have killed it
            MustStand(enemies, "the first blow");
            for (int slot = 0; slot < Wizards; slot++) Hurt(Wizard(slot), enemies[slot], SmallHit);
            yield return Order("strike " + ids);
            for (int slot = 0; slot < Wizards; slot++)
                if (enemies[slot] != null) _moments[slot].Saw(RelicSweepPlan.FirstBlow);
            yield return Wait(0.15f);
            MustStand(enemies, "the deadly blow");
            foreach (var enemy in enemies)
                if (enemy != null) enemy.health.invulnerable = false; // it may be getting up
            yield return Order("kill " + ids);
            yield return Wait(0.3f);
        }

        // The fight kills one enemy, with a blow of the wizard's own, just after it was hurt. These want more, or another kind of kill.
        private IEnumerator KillsFor(int slot, string relic)
        {
            bool pit = Lacks(slot, relic, RelicSweepPlan.PitKill), minion = Lacks(slot, relic, RelicSweepPlan.SummonKill);
            int kills = Lacks(slot, relic, RelicSweepPlan.Streak) ? RelicSweepPlan.StreakKills : pit || minion ? 1 : 0;
            for (int i = 0; i < kills; i++)
            {
                var knight = Enemy.Spawn("Knight", KnightPlace(slot, 3f), Level.levelContainer, false, true, false, false, false);
                HarmlessEnemy.Make(knight); // a blow of its own would end the streak
                yield return Wait(0.2f);
                int id = knight.GetComponent<EnemyNetId>() != null ? knight.GetComponent<EnemyNetId>().Id : -1;
                yield return Until("guest-shows-enemies", FollowLimitSec, () => EveryGuest(g => g.World.Enemies.ContainsKey(id)));
                knight.health.invulnerable = false;
                int had = _moments[slot].Of(RelicSweepPlan.Kill);
                string whom = slot == 0 ? $"{id} -" : $"- {id}";
                yield return Order((pit ? "strike " : minion ? "kill-by-minion " : "kill ") + whom);
                if (pit)
                {
                    yield return Wait(0.15f);
                    knight.fsm.ChangeState("Fall", true); // as the edge of a pit does; the blow before it makes the fall this wizard's
                }
                yield return Until("the-kill-counts", FollowLimitSec, () => _moments[slot].Of(RelicSweepPlan.Kill) > had);
                yield return Wait(0.3f);
            }
        }

        // -- Moments that only some relics wait for --------------------------------------------------

        private const float LowHealth = 0.25f, SecondHeldSec = 0.7f, ShotsLimitSec = 25f;
        private const int Tries = 4;
        private static readonly string[] Shows = { "stats", "max", "arcana", "familiars" };

        // Of the pickup alone. What the wizards share counts for both: each relic comes with two partners.
        private bool ChangesANumber(int slot) => _hostChange.Keys.Any(section => section == "team" || RelicLook.SlotOf(section) == slot && Shows.Contains(RelicLook.NameOf(section)));

        private IEnumerator GiveFellow(int slot, string relic, string[][] given)
        {
            string[]? fellow = RelicSweepPlan.Fellows.FirstOrDefault(f => f[0] == relic);
            if (fellow == null) yield break;
            int to = fellow[2] == RelicSweepPlan.Own ? slot : 1 - slot;
            yield return Give(to, fellow[1]);
            if (Carries(Wizard(slot), relic) && Carries(Wizard(to), fellow[1])) _moments[slot].Saw(RelicSweepPlan.Fellow);
            yield return Compare($"with {fellow[1]} beside it", given, false);
        }

        // Another arcana of another element in the third slot, and back.
        private IEnumerator SwapArcana(int slot, string relic, string[][] given)
        {
            if (!Lacks(slot, relic, RelicSweepPlan.Swap)) yield break;
            var wizard = Wizard(slot);
            var had = wizard.assignedSkills[2];
            string? other = wizard.skillsDict.Values.Where(s => SpellSweepProof.IsOffered(s.skillID) && !s.isBasic && !s.isDash && s.element != had.element
                && s != wizard.stockSkill && !wizard.assignedSkills.Contains(s)).Select(s => s.skillID).OrderBy(id => id, StringComparer.Ordinal).FirstOrDefault();
            if (other == null) yield break;
            yield return Order($"arcana {slot} 2 {other}");
            yield return Wait(HandSec);
            yield return Compare($"with {other} in place of {had.skillID}", given, false);
            yield return Order($"hand {RelicSweepPlan.OwnHand} {slot} x");
            // Its own hand is that of the start. The arcana that this relic needs came after that, and without it the removal looked like a fault (relics-5 2026-12-28_20-14-28).
            var alone = new string[Wizards];
            alone[slot] = relic;
            string needs = RelicSweepPlan.ArcanaOrder(alone);
            if (needs.Length > 0) yield return Order(needs);
            yield return Wait(HandSec);
            yield return Compare($"with {had.skillID} again", given, false);
        }

        private IEnumerator MomentsFor(int slot, string relic)
        {
            var wizard = Wizard(slot);
            if (Lacks(slot, relic, RelicSweepPlan.Parry)) yield return Parry(slot);
            if (Lacks(slot, relic, RelicSweepPlan.Evade))
            {
                var sure = new NumVarStatMod("AutoTestEvade", 2f, 10, VarStatModType.Additive, false);
                wizard.health.evadeStat.AddMod(sure);
                Touch(wizard);
                wizard.health.evadeStat.RemoveMod(sure);
                yield return Wait(0.3f);
            }
            for (int i = 0; i < Tries && Lacks(slot, relic, RelicSweepPlan.DashEvade); i++)
            {
                HostPlaces.Put(wizard, _start[slot]);
                yield return Order($"press {slot} 1 -1 0");
                float until = Time.unscaledTime + 1f;
                while (Time.unscaledTime < until && !(wizard.fsm.currentState is Player.BaseDashState)) yield return null;
                if (wizard.fsm.currentState is Player.BaseDashState) Touch(wizard);
                yield return Wait(1f);
                Heal(wizard); // of a blow that it did not evade
            }
            // The game lets the second button in from some moment of the first cast on, and a cast may be over before.
            for (int i = 0; i < Tries && Lacks(slot, relic, RelicSweepPlan.FromBasic); i++) yield return CutShort(slot, 0, 2, i);
            for (int i = 0; i < Tries && Lacks(slot, relic, RelicSweepPlan.ToDash); i++) yield return CutShort(slot, 2, 1, i);
            if (Lacks(slot, relic, RelicSweepPlan.TimedOut))
            {
                int had = _moments[slot].Of(RelicSweepPlan.Overdrive);
                yield return Order($"overdrive {slot} 0");
                yield return Wait(0.3f);
                yield return Order($"overdrive {slot} 100");
                float until = Time.unscaledTime + 3f;
                while (Time.unscaledTime < until && _moments[slot].Of(RelicSweepPlan.Overdrive) == had) yield return null;
                yield return Order($"overdrive {slot} 1");
                until = Time.unscaledTime + 5f;
                while (Time.unscaledTime < until && Lacks(slot, relic, RelicSweepPlan.TimedOut)) yield return null;
            }
            if (Lacks(slot, relic, RelicSweepPlan.Burned)) yield return Harm(slot, relic);
            if (Lacks(slot, relic, RelicSweepPlan.Held)) yield return StrikeABurningOne(slot);
            if (Lacks(slot, relic, RelicSweepPlan.CritAt))
            {
                Heal(wizard);
                int before = wizard.health.CurrentHealthValue;
                wizard.health.invulnerable = false;
                wizard.health.TakeDamage(new AttackInfo { skillCategory = "", skillID = OurHit, damage = SmallHit, critHitChance = 2f, critDmgModifier = 1.5f, attackerPosition = wizard.transform.position }, null);
                _moments[slot].Saw(RelicSweepPlan.CritAt);
                if (wizard.health.CurrentHealthValue < before) _verdicts.Problem(relic, $"P{slot}: a critical blow took {before - wizard.health.CurrentHealthValue} health");
                yield return Wait(0.3f);
            }
            if (Lacks(slot, relic, RelicSweepPlan.PutOut)) yield return ShotAt(slot, relic, RelicSweepPlan.PutOut);
            if (Lacks(slot, relic, RelicSweepPlan.EnemyShot)) yield return ShotAt(slot, relic, RelicSweepPlan.EnemyShot);
        }

        // It runs over free ground into a blow, as in ParryProof. With little health: one of these relics heals only then.
        private IEnumerator Parry(int slot)
        {
            var wizard = Wizard(slot);
            for (int i = 0; i < Tries && _moments[slot].Of(RelicSweepPlan.Parry) == 0; i++)
            {
                HostPlaces.Put(wizard, _start[slot]);
                wizard.health.CurrentHealthValue = Mathf.Max(2, Mathf.CeilToInt(LowHealth * wizard.health.healthStat.ModifiedValue));
                yield return Wait(0.3f);
                Vector2 way = ((Vector2)KnightPlace(slot, 3f) - _start[slot]).normalized;
                yield return Order($"run {slot} {Text(way.x)} {Text(way.y)}");
                float until = Time.unscaledTime + 2f;
                while (Time.unscaledTime < until && !(wizard.fsm.currentStateName == "Run" && ParryActive(wizard))) yield return null;
                wizard.health.invulnerable = false;
                wizard.health.TakeDamage(new AttackInfo
                {
                    skillCategory = "", skillID = OurHit, damage = 1, attackingVector = -way, knockbackVector = -way, attackerPosition = wizard.transform.position + (Vector3)way,
                }, null);
                yield return Order("stand");
                yield return Wait(1f);
            }
            Heal(wizard);
        }

        private static readonly AccessTools.FieldRef<Player, bool> ParryActive = AccessTools.FieldRefAccess<Player, bool>("parryActive");
        private static readonly System.Reflection.MethodInfo Execute1 = AccessTools.Method(typeof(Attack), "ExecuteAttack");
        private Attack? _touch;

        // An attack touches the wizard: only then does the game ask whether it evades. The object that carries the attack is switched off, so nobody sees it.
        private void Touch(Player wizard)
        {
            if (_touch == null)
            {
                var carrier = new GameObject("RelicSweepTouch");
                carrier.SetActive(false);
                _touch = carrier.AddComponent<Attack>();
            }
            _touch.transform.position = wizard.transform.position;
            _touch.atkInfo = new AttackInfo { skillCategory = "", skillID = OurHit, attackInfoKey = OurHit, damage = 1, attackerPosition = wizard.transform.position };
            wizard.health.invulnerable = false;
            Execute1.Invoke(_touch, new object[] { wizard.hurtBoxTransform.GetComponent<Collider2D>() });
        }

        private IEnumerator CutShort(int slot, int first, int second, int tried)
        {
            HostPlaces.Put(Wizard(slot), _start[slot]);
            yield return Wait(0.2f);
            yield return Order($"press {slot} {first} {second} {Text(0.06f + 0.08f * tried)}");
            yield return Wait(1.5f);
        }

        private static readonly System.Reflection.MethodInfo SetGroupImmune = AccessTools.Method(typeof(PlayerEnemyStatusImmune), "SetStatus");

        // Every kind of harm that the wizard's relic keeps away must stay away. One that acts on harm gets fire. The same blow must harm the other wizard, or it shows
        // nothing: struck in nobody's name ("") a burn had no numbers and was over with the next frame, so no wizard ever burned here (relics-2 2026-12-28_22-02-31).
        // PlayerEnemyStatusImmune keeps all harm away from EVERY wizard and enemy (its SetStatus goes through activePlayers), so for that comparison it is off for a moment on both
        // screens; with it, the friend has to stay unharmed as well (relics-1 2026-12-29_15-24-46: no blow could harm him, and the step took that for a blow that does nothing).
        private IEnumerator Harm(int slot, string relic)
        {
            var wizard = Wizard(slot);
            foreach (string[] harm in RelicSweepPlan.Harms)
            {
                bool immune = relic == RelicSweepPlan.AllImmune || Carries(wizard, harm[1]);
                if (!immune && (relic != BurstOnDotItem.staticID || harm[0] != "burn")) continue;
                var other = Wizard(1 - slot);
                bool forAll = relic == RelicSweepPlan.AllImmune;
                if (immune && !Carries(other, harm[1]) && !Carries(other, RelicSweepPlan.AllImmune))
                {
                    if (forAll) yield return Order($"group-immune {slot} 0");
                    StrikeWith(harm[0], other);
                    yield return Wait(0.1f);
                    if (!Harmed(other)) _verdicts.Problem(relic, $"P{slot}: proves nothing: the blow that can {harm[0]} does not harm the wizard without the relic either");
                    if (harm[0] == "freeze") yield return Wait(1.2f); // a second of ice
                    yield return Order("calm");
                    Heal(other);
                    if (forAll)
                    {
                        yield return Order($"group-immune {slot} 1");
                        yield return Wait(0.6f); // the next blow counts again
                        StrikeWith(harm[0], other);
                        yield return Wait(0.1f);
                        if (Harmed(other)) _verdicts.Problem(relic, $"P{slot}: a blow that can {harm[0]} harmed the friend, whom this relic keeps safe too");
                        yield return Order("calm");
                        Heal(other);
                    }
                }
                StrikeWith(harm[0], wizard);
                yield return Wait(0.1f);
                bool harmed = Harmed(wizard);
                if (immune && harmed) _verdicts.Problem(relic, $"P{slot}: a blow that can {harm[0]} did, though a relic keeps that away");
                if (immune || harmed) _moments[slot].Saw(RelicSweepPlan.Burned);
                yield return Wait(0.6f); // the next blow counts again
                yield return Order("calm");
            }
            Heal(wizard);
        }

        private static void StrikeWith(string harm, Player wizard)
        {
            Heal(wizard);
            wizard.health.invulnerable = false;
            var blow = new AttackInfo { skillCategory = "Enemy", skillID = OurHit, damage = 1, attackerPosition = wizard.transform.position };
            switch (harm)
            {
                case "burn": blow.elementType = ElementType.Fire; blow.burnChance = 2f; blow.burnLevel = 1; break;
                case "freeze": blow.elementType = ElementType.Water; blow.freezeChance = 2f; blow.freezeDuration = 1f; break;
                case "poison": blow.elementType = ElementType.Earth; blow.poisonChance = 2f; blow.poisonLevel = 1; break;
                case "shock": blow.elementType = ElementType.Lightning; blow.shockChance = 2f; blow.shockLevel = 1; break;
                case "slow": blow.elementType = ElementType.Water; blow.slowChance = 2f; blow.slowLevel = 1; break;
            }
            wizard.health.TakeDamage(blow, null);
        }

        private static bool Harmed(Entity one) => one.fsm.currentStateName == "Frozen" || one.dotManager.dotDict.Values.Any(harm => !harm.isBuff);

        private IEnumerator StrikeABurningOne(int slot)
        {
            var knight = Enemy.Spawn("Knight", KnightPlace(slot, 3f), Level.levelContainer, false, true, false, false, false);
            HarmlessEnemy.Make(knight);
            yield return Wait(0.2f);
            int id = knight.GetComponent<EnemyNetId>() != null ? knight.GetComponent<EnemyNetId>().Id : -1;
            yield return Until("guest-shows-enemies", FollowLimitSec, () => EveryGuest(g => g.World.Enemies.ContainsKey(id)));
            for (int i = 0; i < Tries && knight != null && knight.health.CurrentHealthValue > 0 && _moments[slot].Of(RelicSweepPlan.Held) == 0; i++)
            {
                knight.health.invulnerable = false;
                Burn(knight, Wizard(slot));
                yield return Wait(0.15f);
                if (knight == null) break;
                if (!Harmed(knight)) continue;
                knight.health.invulnerable = false;
                _moments[slot].Saw(RelicSweepPlan.Held);
                yield return Order("strike " + (slot == 0 ? $"{id} -" : $"- {id}"));
            }
            yield return Wait(0.3f);
            KillAll();
            yield return Wait(0.3f);
        }

        // An archer shoots at the wizard until the moment came. Some relics make the shield that puts its arrows out, others only notice it: then it is made for them.
        private IEnumerator ShotAt(int slot, string relic, string moment)
        {
            bool shield = moment == RelicSweepPlan.PutOut && relic == BuffOnProjectileNegate.staticID;
            if (shield) yield return Order("shield " + slot);
            SpawnAgainst(slot, "Archer", 4f);
            float until = Time.unscaledTime + ShotsLimitSec;
            while (Time.unscaledTime < until && _moments[slot].Of(moment) == 0)
            {
                foreach (int s in new[] { 0, 1 }) Heal(Wizard(s));
                yield return null;
            }
            KillAll();
            if (shield)
            {
                // The guest's arrow may still be on its way, and what the host's shield did shows there at this one. Taken off in the frame of the stop, it was gone
                // 70 ms before the arrow came (relics-12 2026-12-28_22-45-12, 111.2 s).
                yield return Wait(ShotsMeet.WaitSec);
                yield return Order("unshield");
            }
            yield return Wait(0.5f);
        }

        private void Hurt(Player wizard, Enemy? by, int damage)
        {
            if (wizard.IsDead) return;
            // Some relics leave a wizard with a single point of health.
            if (damage < Deadly) damage = Mathf.Min(damage, wizard.health.CurrentHealthValue - 1);
            if (damage <= 0) { Test.Note("not-hit", $"P{wizard.playerID} has {wizard.health.CurrentHealthValue} health"); return; }
            wizard.health.invulnerable = false; // after the last hit
            wizard.health.TakeDamage(new AttackInfo
            {
                entity = by, gameObject = by != null ? by.gameObject : null, skillCategory = by != null ? by.skillCategory : "",
                skillID = OurHit, damage = damage, showDamageNumber = true,
                attackerPosition = by != null ? by.transform.position : wizard.transform.position,
            }, by);
        }

        // What an orb, a coin and a gem do when the host picks them up.
        private static void Reward(Player wizard)
        {
            const int amount = 10;
            if (!wizard.IsDead) wizard.health.RestoreHealth(amount, true, true, false, true);
            PickupSyncPatch.RelayHeal(wizard, amount);
            Player.goldWallet.Deposit(amount);
            PickupSyncPatch.SendGold((byte)wizard.playerID, amount);
            Player.platWallet.Deposit(amount);
            PickupSyncPatch.SendEvent(PickupSyncPatch.KindPlat, (byte)wizard.playerID, w => w.Write(amount));
        }

        // A real shelf of the host's; the guest learns of the purchase by the mod's message. Always in the same
        // place: StoreStockSync knows shelves by theirs, and only so many of them.
        private IEnumerator Buy(Player wizard, int price)
        {
            var shelf = UnityEngine.Object.Instantiate(ItemStoreItem.Prefab, (Vector3)_start[wizard.playerID] + 2f * Vector3.up, Quaternion.identity)
                .GetComponent<ItemStoreItem>();
            yield return Wait(0.1f); // its Start picks something at random
            if (shelf == null) { Test.Note("no-shelf", "the shelf found nothing to sell and is gone"); yield break; }
            AccessTools.Field(typeof(ItemStoreItem), "itemID").SetValue(shelf, Filler);
            shelf.isOnSale = false;
            shelf.costStat.Initialize(price, true);
            bool bought = !wizard.IsDead && shelf.Buy(wizard);
            if (bought) _moments[wizard.playerID].Saw(RelicSweepPlan.Bought);
            _shelfTried |= bought;
            if (!bought) Test.Note("not-bought", $"P{wizard.playerID} at {shelf.Cost} with {Player.goldWallet.balance} gold");
            yield return Wait(0.1f);
        }

        // -- Comparing ---------------------------------------------------------------------------

        // Both screens get some seconds to show the same. What still differs then is a difference.
        private IEnumerator Compare(string when, string[][] given, bool mustBeGone)
        {
            SortedDictionary<string, string> host = null!, guest = null!, found = null!;
            float same = Time.unscaledTime, limit = same + CompareLimitSec, next = 0f;
            yield return Until("compare", CompareLimitSec + 5f, () =>
            {
                float now = Time.unscaledTime;
                if (now < next) return false;
                next = now + LookEverySec;
                host = RelicLook.Change(_base, _look = Look());
                guest = RelicLook.Change(_guestBase, _guestLook);
                found = RelicLook.Differences(host, guest);
                if (found.Any(d => !IsKnown(RelicSweepPlan.ByDesign, given, d.Key)) || (mustBeGone && Left(host, given).Any())) same = now;
                return now - same >= SameSec || now >= limit;
            });

            foreach (var difference in found)
                if (difference.Key != "error" && !IsKnown(RelicSweepPlan.ByDesign, given, difference.Key))
                    Blame(given, difference.Key, $"{when}, {difference.Key}: {difference.Value}");
            foreach (var side in new[] { host, guest })
            {
                string where = side == host ? "host" : "guest";
                if (side.TryGetValue("error", out string error)) Blame(given, "error", $"{when}, error on the {where}: {error}");
                if (!mustBeGone) continue;
                foreach (string section in Left(side, given))
                    Blame(given, section, $"{when} the {where} still has in {section}: {side[section]}");
            }
            if (!mustBeGone)
            {
                _hostChange = host;
                _changed = RelicLook.Fields(host, guest).ToList();
                foreach (string number in _changed)
                    if (!_numbers.ContainsKey(number)) _numbers[number] = string.Join(" ", given.SelectMany(g => g).ToArray());
            }
            if (host.ContainsKey("error") || guest.ContainsKey("error"))
            {
                _base = Look(); // told once
                _guestBase = _guestLook;
            }
        }

        private static readonly string[] GoneWithTheRelic = { "relics", "max", "stats", "arcana", "familiars", "team" };

        private static List<string> Left(SortedDictionary<string, string> change, string[][] given) => change.Keys.Where(section =>
            GoneWithTheRelic.Contains(RelicLook.NameOf(section)) && !IsKnown(RelicSweepPlan.Stays, given, section)).ToList();

        private static bool IsKnown(string[][] list, string[][] given, string section) =>
            IsKnown((relic, name) => RelicSweepPlan.ReasonOf(list, relic, name), given, section);

        private static bool IsKnown(Func<string, string, string?> reason, string[][] given, string section)
        {
            int slot = RelicLook.SlotOf(section);
            string name = RelicLook.NameOf(section);
            return Enumerable.Range(0, Wizards).Any(s => (slot < 0 || slot == s) && given[s].Any(r => reason(r, name) != null));
        }

        // Of several relics on one wizard, those that the difference names; all of them if it names none.
        private void Blame(string[][] given, string section, string text)
        {
            Test.Note("differs", string.Join(" + ", given.SelectMany(g => g).ToArray()) + ": " + text); // the verdicts come at the end
            int slot = RelicLook.SlotOf(section);
            // In a duel each relic also acts on the other wizard.
            if ((slot < 0 || Duel) && given.All(g => g.Length == 1))
            {
                _verdicts.SharedProblem(given[0][0], given[1][0], RelicLook.NameOf(section), text);
                return;
            }
            var suspects = Enumerable.Range(0, Wizards).Where(s => slot < 0 || s == slot).SelectMany(s => given[s]).Distinct().ToList();
            var named = suspects.Where(r => text.Contains(r)).ToList();
            foreach (string relic in named.Count > 0 ? named : suspects) _verdicts.Problem(relic, text);
        }

        // -- Floors ------------------------------------------------------------------------------

        private IEnumerator Floors(int half)
        {
            var batches = RelicSweepPlan.LoadBatches;
            int rounds = batches.Length / 2;
            for (int round = 0; round < rounds; round++)
            {
                int first = half * rounds + round;
                var given = new[] { batches[first], batches[(first + rounds) % batches.Length] };
                string floor = GameController.levelNameList[round % GameController.levelNameList.Count];
                for (bool again = false; ; again = true)
                {
                    yield return Attempt(Through(given, floor));
                    if (_failure == null) break;
                    // Those the exception names are left out the second time.
                    string failure = _failure;
                    var all = given.SelectMany(g => g).ToList();
                    var named = all.Where(r => failure.Contains(r)).ToList();
                    foreach (string relic in named.Count > 0 ? named : all) _verdicts.Problem(relic, "the round broke off: " + failure);
                    yield return Recover();
                    if (again || named.Count == 0) break;
                    given = given.Select(g => g.Except(named).ToArray()).ToArray();
                }
            }
            // The other half gives each relic to the other wizard.
            var relics = batches.SelectMany(b => b).ToList();
            foreach (var verdict in _verdicts.Result(relics, 1)) Tell("relic-load." + verdict.Key, verdict.Key, verdict.Value);
            TellNumbers();
        }

        // For the coverage checklist. One that changed differently somewhere is in the line of its relic, which fails the run.
        private void TellNumbers()
        {
            foreach (var number in _numbers) Test.Pass("stat." + number.Key, "changed alike on both screens, first with " + number.Value);
        }

        private IEnumerator Through(string[][] given, string floor)
        {
            yield return Prepare("reset");
            foreach (int slot in new[] { 0, 1 })
                foreach (string relic in given[slot]) yield return Give(slot, relic);
            yield return Compare("after the pickup", given, false);
            var low = new int[Wizards]; // or a heal would show nothing
            foreach (int slot in new[] { 0, 1 }) low[slot] = Wizard(slot).health.CurrentHealthValue = Mathf.Max(2, Mathf.CeilToInt(0.5f * Wizard(slot).health.healthStat.ModifiedValue));
            yield return Wait(SameSec);
            foreach (string scene in new[] { floor, Scene })
            {
                yield return Enter(scene);
                foreach (int slot in new[] { 0, 1 })
                    foreach (string relic in given[slot].Intersect(RelicSweepPlan.HealsOnLoad))
                        if (scene == floor && Wizard(slot).health.CurrentHealthValue <= low[slot])
                            _verdicts.Problem(relic, $"P{slot}: proves nothing: no heal came about (it entered {scene} with {low[slot]} health and has {Wizard(slot).health.CurrentHealthValue})");
                yield return Compare("in " + scene, given, false);
            }
            yield return Order("remove");
            yield return Compare("after the removal", given, true);
            foreach (int slot in new[] { 0, 1 })
                foreach (string relic in given[slot]) _verdicts.Tried(relic, slot);
            Test.Note("floors", $"P0 {string.Join(" ", given[0])}; P1 {string.Join(" ", given[1])}; through {floor}");
        }

        protected override void Judge(bool isHost)
        {
            if (!isHost) { Test.Pass("followed", $"{_order} orders"); return; }
            if (Duel)
            {
                string landed = $"{_struck} of {_strikes} blows between the wizards counted";
                if (_struck > 0) Test.Pass("fought", landed); else Test.Fail("fought", landed);
                return;
            }
            if (_part >= FirstFloors) return;
            if (_shelfTried) Test.Pass("bought", "the shelf sold something"); else Test.Fail("bought", "no purchase succeeded in the whole part");
        }
    }
}
#endif
