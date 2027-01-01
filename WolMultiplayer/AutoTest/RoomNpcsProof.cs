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
    // room-npcs (2 instances): the doctor, the banker, the tailor and the collector in the rooms that a floor has
    // for them. Each deals three times, on a floor of its own: with the guest, with the host, and with the guest
    // once more, who then carries the token that makes the deal better. The wizard is put in front of the npc and its
    // player presses Interact until the deal is done and the dialogue is over; the collector takes a relic that falls
    // into its well. Then nobody presses anything, and what the deal has changed since before it must be the same
    // on both screens: health, gold, platinum, arcana, relics, every modifier of the outfit, and what lies on the
    // floor. The host also looks whether the right thing has changed at all:
    //   doctor      a relic more; without the token an arcana less. At first the guest carries a group of relics that the
    //               doctor's relic joins at once (npc.doctor-group). Both screens show as often that he thinks.
    //   banker      no gold left, more platinum
    //   tailor      the outfit is stronger; without the token 100 gold less
    //   collector   gold for the relic
    // Then the guest deals while the shared gold changes, between its deal and the host hearing of it (Meanwhile):
    //   banker-coin     the host picks up 7 gold: they stay, and the banker pays for 300 gold what the game's own TradeGold does
    //   banker-spent    somebody has spent 200 of the 300: it counts as what the game pays for 100, and the guest gives the rest back
    //   banker-unanswered  the same, and the host's answer is lost as when the connection breaks. The guest hears it again as
    //                   when it is back. (The break itself is not part of this, here and in the next two.)
    //   banker-unanswered-floor  the same, but before that everybody goes to the next floor
    //   banker-unheard-floor     the guest's trade itself is lost, and the next floor comes: the host's last answer is to an
    //                   earlier trade, so this one is given back whole
    //   Without the fix: in OwnTrade.Answer take counts whatever the number is. Expected then: some platinum too many on the
    //   guest in banker-unheard-floor. In NpcOwnershipPatch.AnswerAgain return at once: too many in all three.
    //   banker-unheard  the host does not believe the first trade: gold and platinum are as before, the guest trades again,
    //                   and is paid once
    //   tailor-spent    250 of the 300 are gone: no better outfit on any screen, and nothing is paid
    //   tailor-spent-floor  the same, and the host's refusal reaches the guest while the next floor loads: its wizard is still there then
    //   tailor-broken   the host has been paid and the line is cut before the guest's own word for its better outfit (PlayerConfig) gets there. Back in
    //                   its place the guest has the better outfit, on both screens, and the gold is gone once
    //   Without the fix: in PlayerConfigSync.TailorPaid return at once. Expected then: no better outfit in tailor-broken, and the gold gone.
    //   Without the fix (the host's answer): in NpcOwnershipPatch.OwnTradeCounts return at once. Expected then: the guest has
    //   19 platinum more than the host in banker-spent and 28 in banker-unheard. Without GoldBalance.TellAgain for the
    //   tailor (FloorLootSync.HostRequested): 100 gold less on the guest in tailor-spent. Without OutfitRefused in GuestClaims.Correct: "Hope upgraded True"
    //   on the guest only in tailor-spent. With a cast in place of the bytes in BankerTrade.For: 10 platinum, not 9, in banker-spent.
    // Then both talk to the same one at once, each on its own screen (RoomNpcsTogether.cs).
    // One line per deal: npc.<name>-<who>. The screens are compared through files (as in RelicSweepProof), so that
    // the comparison does not depend on the messages under test.
    [Scenario("room-npcs")]
    internal sealed partial class RoomNpcsProof : SoakSession, IAutoTestScenario
    {
        private const int Wizards = 2, Talks = 3;
        private const int StartGold = 300, Coin = 7;
        private const int MostFloors = 4;       // until one has the room
        private const float PressEverySec = 0.8f;
        private const float FollowLimitSec = 10f, DealLimitSec = 60f, CompareLimitSec = 8f;
        private const float SameSec = 1f;       // the screens agree for so long
        private const float AwayLimitSec = 30f;  // until the host misses the guest
        private const float SettleSec = 2f;     // what the deal has dropped lies still
        private const float LookEverySec = 0.15f;
        private const float EnemyFree = 12f;    // no npc talks with an enemy near it
        private const int Deadly = 99999;
        private const int StandardArcana = 2;
        private const string Arcana = "ShootFireArc";
        private const string WellRelic = "PlayerStart";

        private static readonly string[] Npcs = { "Doctor", "Banker", "Tailor", "Collector" };
        private static readonly string[] Floors = { "Ice", "Earth" }; // in turn: a wizard is let go only on another one
        private static readonly Vector2 InFront = new Vector2(0f, -0.8f), Aside = new Vector2(1.5f, -1.5f);

        private static string _room = ""; // host: the field of the generator

        private readonly StageFile _orders = new StageFile("room-npcs-orders"), _answers = new StageFile("room-npcs-answers");
        private int _order;
        private float _nextRead;

        // Both screens: the deal of the moment.
        private string _name = "";
        private int _talker = -1;
        private Npc? _npc;
        private bool _pressed;
        private float _nextPress;

        // Host.
        private int _guestOrder, _floorsLoaded;
        private bool _guestDone, _guestHeld;
        private string _guestLook = "";

        public RoomNpcsProof(IScenarioHost test) : base(test, versus: false)
        {
            (test.IsHostRole ? _orders : _answers).Clear();
            InputCapture.SetScriptedProvider(Poll);
        }

        // Only from the order to lose the line on, and until the next one after the return.
        private bool _breaks;
        protected override bool MayLoseConnection => _breaks;
        protected override bool ComesBack => _breaks;

        protected override string? CannotRun => Guests == 1 ? null : "this test needs exactly one guest";

        public new void Tick(float now)
        {
            base.Tick(now);
            if (!LoadingScreen.loading) _loadsSince = Time.unscaledTime;
            if (_refusal != null && Time.unscaledTime - _loadsSince >= GuestLoadsTooSec && NetManager.IsConnected)
            {
                byte[] refusal = _refusal;
                _refusal = null;
                _holdRefusal = false;
                NetManager.SendToSlot(1, MsgType.OutfitRefused, refusal);
            }
            if (now < _nextRead || !NetManager.IsConnected) return;
            _nextRead = now + LookEverySec;
            if (Test.IsHostRole) ReadAnswer(); else Follow();
        }

        // -- Both screens ------------------------------------------------------------------------

        private static Player Wizard(int slot) => GameController.playerScripts[slot];

        private static string Look()
        {
            string look = WizardLook.Capture(Wizards);
            for (int slot = 0; slot < Wizards; slot++) look += $"P{slot}.outfit|{Wizard(slot).outfitID} upgraded {Wizard(slot).outfitEnhanced}\n";
            foreach (var kind in SceneThings.All<PickupItem>().GroupBy(item => item.GetType().Name))
                look += $"floor|{kind.Key} x{kind.Count()}\n";
            return look + LookOfCards() + $"doctor|thought {_thoughts} times\n";
        }

        private static int _thoughts;
        private static bool _watched;

        // The game's own on the screen of the one who talks, the mod's on the other.
        private static void WatchDoctor()
        {
            if (_watched) return;
            _watched = true;
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(PlayerConfigSync), "OnRefused"), prefix: new HarmonyMethod(typeof(RoomNpcsProof), nameof(SeeRefusal)));
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(EmoteEmitter), "Emit"), prefix: new HarmonyMethod(typeof(RoomNpcsProof), nameof(SeeEmote)));
        }

        private static int _refusedInLoad; // guest

        private static void SeeRefusal()
        {
            if (LoadingScreen.loading) _refusedInLoad++;
        }

        private static void SeeEmote(EmoteType __0, Vector3? __2)
        {
            const int Hmm = 4;
            var doctor = (int)__0 == Hmm && __2 != null ? Find("Doctor") : null;
            if (doctor != null && Vector2.Distance(doctor.transform.position, __2!.Value) < 4f) _thoughts++;
        }

        private static Npc? Find(string name) => SceneThings.All<Npc>().FirstOrDefault(n => n.GetType().Name == name + "Npc");

        private void Carry(string order)
        {
            string[] words = order.Split(' ');
            switch (words[0])
            {
                case "ready": // <npc> [gold]
                    WatchDoctor();
                    _name = words[1];
                    _talker = -1;
                    _stop = _together = false;
                    _npc = Find(_name);
                    Player.goldWallet.balance = words.Length > 2 ? int.Parse(words[2]) : StartGold;
                    // The tailor serves an outfit once.
                    var own = Wizard(InputCapture.LocalSlot);
                    OutfitUpgrade.Set(own, false);
                    // The doctor takes an arcana each time, and has nothing for a wizard without one.
                    if ((_name == "Doctor" || _name == "Shuffler") && own.assignedSkills[StandardArcana] == null)
                    {
                        own.AssignSkillSlot(StandardArcana, Arcana, false, false);
                        own.lowerHUD.cooldownUI.RefreshEntries();
                    }
                    break;
                case "talk": // <slot>
                    _talker = int.Parse(words[1]);
                    break;
                case "together":
                case "go": CarryTogether(words); break;
                case "stop":
                    _stop = true;
                    break;
                case "mute": // the guest's config gets lost from now on
                    if (Test.IsHostRole) break;
                    _mute = true;
                    F4Patches.Harmony.Patch(AccessTools.Method(typeof(NetManager), "SendMsg", new[] { typeof(MsgType), typeof(byte[]), typeof(DeliveryMode) }),
                        prefix: new HarmonyMethod(typeof(RoomNpcsProof), nameof(IsSaid)));
                    break;
                case "cut":
                    _stop = true;
                    if (Test.IsHostRole) break;
                    _talker = -1;
                    _breaks = true;
                    Diagnostics.SyncRecorder.EndFile(forGood: false); // cut off, this screen cannot show what the host shows
                    Test.Note("dropped", F4HardDrop.Execute());
                    _mute = false;
                    break;
                case "back":
                    _breaks = false;
                    break;
                case "altered": // <slot>
                    int slot = int.Parse(words[1]);
                    if (OutfitUpgrade.On(Wizard(slot))) OutfitWays.Worn(Test, "Tailor", slot);
                    break;
            }
        }

        private static bool _mute;
        private static int _unsaid; // configs that the host never got

        private static bool IsSaid(MsgType __0)
        {
            if (!_mute || __0 != MsgType.PlayerConfig) return true;
            Diagnostics.SyncRecorder.StepApart("what the own wizard wears is not sent");
            _unsaid++;
            return false;
        }

        // Known only on the screen of the one who talks.
        private bool DealDone()
        {
            switch (_name)
            {
                case "Doctor": return Traverse.Create(_npc).Field("prescriptionWritten").GetValue<bool>();
                case "Banker": return Traverse.Create(_npc).Field("goldTraded").GetValue<bool>();
                case "Tailor": return OutfitUpgrade.On(Wizard(_talker));
                default: return _greeted; // the well does the rest
            }
        }

        private bool _greeted;

        private bool _stop; // no new talk

        private bool TalkOver => _talker >= 0 && _npc != null && (_stop || DealDone()) && Wizard(_talker).fsm.currentStateName != "Paused";

        private InputState Poll()
        {
            var state = new InputState();
            bool isThere = _talker < 0 || Wizard(_talker) != null; // gone while the floor changes
            if (_together) TalkTogether();
            if (_pressed)
            {
                _pressed = false;
                state.ReleasedButtons.Add("Interact");
            }
            else if (_talker == InputCapture.LocalSlot && isThere && _npc != null && !TalkOver && !Holds && Time.unscaledTime >= _nextPress)
            {
                _nextPress = Time.unscaledTime + PressEverySec;
                _pressed = true;
                state.PressedButtons.Add("Interact");
                state.HeldButtons.Add("Interact");
            }
            if (_talker >= 0 && Wizard(_talker) != null) _greeted |= Wizard(_talker).fsm.currentStateName == "Paused";
            return state;
        }

        // -- Guest -------------------------------------------------------------------------------

        private void Follow()
        {
            if (LoadingScreen.loading || GameController.playerScripts == null || Wizard(0) == null || Wizard(1) == null) return;
            string text = _orders.Read();
            int bar = text.IndexOf('|');
            if (bar > 0 && int.TryParse(text.Substring(0, bar), out int number) && number > _order)
            {
                _order = number;
                _greeted = false;
                Carry(text.Substring(bar + 1));
            }
            // The first line says after which order this is and whether the talk is over, the last that nothing is missing.
            if (_order > 0) _answers.Write($"{_order} {TalkOver} {AtTheDeal}\n{Look()}end");
        }

        // -- Host --------------------------------------------------------------------------------

        private void ReadAnswer()
        {
            string text = _answers.Read();
            int line = text.IndexOf('\n');
            if (line < 0 || !text.EndsWith("\nend")) return;
            string[] first = text.Substring(0, line).Split(' ');
            _guestOrder = int.Parse(first[0]);
            _guestDone = bool.Parse(first[1]);
            _guestHeld = bool.Parse(first[2]);
            _guestLook = text.Substring(line + 1, text.Length - line - 4);
        }

        private void Send(string order)
        {
            _orders.Write(++_order + "|" + order);
            _greeted = false;
            Carry(order);
        }

        private IEnumerator Order(string order)
        {
            Send(order);
            yield return Until("guest-follows-" + order.Split(' ')[0], FollowLimitSec, () => _guestOrder == _order);
        }

        /// <summary>Host: every floor from now on has this room, if it has one for a person at all.</summary>
        internal static void ForceRoom(string person)
        {
            if (_room == "")
                F4Patches.Harmony.Patch(AccessTools.Method(typeof(LayoutGenerator), "GetMiscRoom"),
                    prefix: new HarmonyMethod(typeof(RoomNpcsProof), nameof(ThatRoom)));
            _room = person.ToLowerInvariant() + "Room";
        }

        private static bool ThatRoom(ref RoomStub __result)
        {
            __result = (RoomStub)AccessTools.Field(typeof(LayoutGenerator), _room).GetValue(null);
            return false;
        }

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            // First, while the guest cannot have the doctor's part of the group from another deal.
            yield return Deal("Doctor", "group", 1, SpellDiscount.staticID, RelicDiscount.staticID);
            for (int talk = 0; talk < Talks; talk++)
                foreach (string name in Npcs)
                    yield return talk == 2 ? Deal(name, "token", 1, "Token" + name) : Deal(name, talk == 1 ? "host" : "guest", 1 - talk);
            foreach (string how in new[] { "coin", "spent", "unanswered", "unanswered-floor", "unheard-floor", "unheard" }) yield return Deal("Banker", how, 1);
            yield return AllTogether();
            foreach (string how in new[] { "spent", "spent-floor", "broken" }) yield return Deal("Tailor", how, 1);
        }

        // -- Host: something happens just before it hears of the guest's deal ------------------------

        private static string _meanwhile = ""; // once
        private const string BankersJoy = "AwwYis", TailorsSparkle = "SparkleAura"; // the guest shows them as it asks
        private static Vector3? _moved;
        private static bool _loseAnswer, _holdRefusal;
        private static byte[]? _refusal; // held until the next floor loads
        private const float GuestLoadsTooSec = 0.3f;
        private float _loadsSince;
        private static int _pays; // the game's banker, for what the trade counts for

        private static void Meanwhile(string how)
        {
            if (_meanwhile == "")
            {
                HarmonyMethod Own(string name) => new HarmonyMethod(typeof(RoomNpcsProof), name);
                F4Patches.Harmony.Patch(AccessTools.Method(typeof(PickupSyncPatch), "Receive"), prefix: Own(nameof(BeforeLoot)), postfix: Own(nameof(AfterLoot)));
                F4Patches.Harmony.Patch(AccessTools.Method(typeof(FloorLootSync), "HostRequested"), prefix: Own(nameof(BeforeRequest)));
                F4Patches.Harmony.Patch(AccessTools.Method(typeof(NetManager), "SendToSlot", new[] { typeof(int), typeof(MsgType), typeof(byte[]) }),
                    prefix: Own(nameof(BeforeAnswer)));
            }
            _meanwhile = how;
        }

        private static bool BeforeLoot(int __0, byte[] __1)
        {
            if (__0 != 1 || __1[0] != PickupSyncPatch.KindBanker) return true;
            bool heard = _meanwhile != "unheard-floor";
            switch (_meanwhile)
            {
                case "coin": // as Gold.OnTriggerStay2D and its relay
                    Player.goldWallet.Deposit(Coin);
                    PickupSyncPatch.SendGold(0, Coin);
                    break;
                case "spent":
                    Spend(200);
                    break;
                case "unanswered":
                case "unanswered-floor":
                    Spend(200);
                    _loseAnswer = true;
                    break;
                case "unheard-floor": // the guest has paid all it had
                    Diagnostics.SyncRecorder.PurseApart(0, begins: true);
                    Diagnostics.SyncRecorder.DealRefused(1, BankersJoy);
                    break;
                case "unheard": // at no banker
                    _moved = Wizard(1).transform.position;
                    Wizard(1).transform.position += new Vector3(100f, 0f);
                    Diagnostics.SyncRecorder.DealRefused(1, BankersJoy);
                    break;
            }
            _meanwhile = "over";
            return heard;
        }

        private static void AfterLoot()
        {
            if (_moved != null) Wizard(1).transform.position = _moved.Value;
            _moved = null;
        }

        private static bool BeforeAnswer(MsgType __1, byte[] __2)
        {
            if (_holdRefusal && __1 == MsgType.OutfitRefused)
            {
                _refusal = __2;
                return false;
            }
            if (!_loseAnswer || __1 != MsgType.LootEvent || __2[0] != PickupSyncPatch.KindBanker) return true;
            _loseAnswer = false;
            return false;
        }

        private static void BeforeRequest(FloorRequest __1)
        {
            if (!_meanwhile.StartsWith("spent") || __1.Kind != FloorRequestKind.Tailor) return;
            Spend(250);
            Diagnostics.SyncRecorder.DealRefused(1, TailorsSparkle);
            _holdRefusal = _meanwhile == "spent-floor";
            _meanwhile = "over";
        }

        private static void Spend(int gold)
        {
            Player.goldWallet.Withdraw(gold);
            NpcOwnershipPatch.RelayBuy(0, gold, 0, PickupSyncPatch.GrantNone, "");
        }

        private Npc? _here; // host: null when no floor had the room, which is said then

        private IEnumerator FloorWith(string name, string check)
        {
            ForceRoom(name);
            _here = null;
            for (int tries = 0; tries < MostFloors && _here == null; tries++)
            {
                yield return Load(Floors[_floorsLoaded++ % Floors.Length]);
                _here = Find(name);
            }
            if (_here == null) Test.Fail(check, $"none of {MostFloors} floors had the room");
            else yield return ClearOfEnemies(_here);
        }

        private SortedDictionary<string, string> _change = null!, _apart = null!; // host: what a deal did here, and where the guest shows something else

        private IEnumerator Compare(string before, string guestBefore, Func<string, string> seen)
        {
            float same = Time.unscaledTime, until = same + CompareLimitSec;
            yield return Until("compare", CompareLimitSec + 5f, () =>
            {
                _change = RelicLook.Change(before, seen(Look()));
                _apart = RelicLook.Differences(_change, RelicLook.Change(guestBefore, seen(_guestLook)));
                if (_apart.Count > 0) same = Time.unscaledTime;
                return Time.unscaledTime - same >= SameSec || Time.unscaledTime >= until;
            });
        }

        private IEnumerator Deal(string name, string how, int talker, params string[] carries)
        {
            string check = $"npc.{name.ToLowerInvariant()}-{how}";
            yield return FloorWith(name, check);
            Npc? npc = _here;
            if (npc == null) yield break;

            foreach (string relic in carries) FoundRelic.Give(talker, relic);
            yield return Order("ready " + name);
            if (name == "Banker" && how != "token") // with one in the hands of a wizard he pays more
                _pays = how == "unheard-floor" ? 0 : GamePays(how == "spent" || how.StartsWith("unanswered") ? StartGold - 200 : StartGold);
            Vector2 at = npc.transform.position;
            PlaceEverywhere(Wizard(talker), at + InFront);
            PlaceEverywhere(Wizard(1 - talker), at + Aside);
            yield return Wait(SettleSec);
            // The wizards and what lies about are others on another floor.
            bool nextFloor = how.EndsWith("-floor"), broken = how == "broken";
            string Seen(string look) => !nextFloor && !broken ? look :
                string.Join("", look.Split('\n').Where(l => l.StartsWith("gold|") || l.StartsWith("platinum|") || l.StartsWith("P1.outfit|") || broken && l.StartsWith("P1.stats|")).Select(l => l + "\n").ToArray());
            string before = Seen(Look()), guestBefore = Seen(_guestLook);

            bool meanwhile = how == "coin" || how.StartsWith("spent") || how.StartsWith("un");
            if (meanwhile) Meanwhile(how);
            if (broken) yield return Order("mute");
            yield return Order("talk " + talker);
            float limit = Time.unscaledTime + DealLimitSec;
            if (how == "spent-floor")
            {
                // The floor is left at once: until the refusal is there the two screens have different outfits.
                yield return Until("refusal", DealLimitSec + 5f, () => Time.unscaledTime >= limit || _refusal != null);
                if (_refusal == null) { _holdRefusal = false; Test.Fail(check, "the host refused nothing"); yield break; }
            }
            else if (meanwhile)
            {
                yield return Until("meanwhile", DealLimitSec + 5f, () => Time.unscaledTime >= limit || _meanwhile == "over");
                if (name == "Tailor") yield return Order("stop"); // else it asks for ever
                yield return Wait(1f); // what the guest answered before it heard of it is old by then
            }
            if (broken)
            {
                yield return Until("paid", DealLimitSec + 5f, () => Time.unscaledTime >= limit || Player.goldWallet.balance < StartGold);
                // Not Order: the answer to this one may be lost with the connection. Then it came only when the guest was back, and nobody was away
                // any more (2026-12-28_19-10-30).
                Send("cut");
                yield return Until("away", AwayLimitSec, () => Departures.IsAway(1));
                yield return Until("back", ComeBackLimitSec, () => NetManager.IsSlotConnected(1) && EverybodyIn(SceneManager.GetActiveScene().name));
                yield return Order("back");
            }
            else if (how != "spent-floor") yield return Until("deal", DealLimitSec + 5f, () => Time.unscaledTime >= limit || (talker == 0 ? TalkOver : _guestDone));
            if (broken ? Player.goldWallet.balance == StartGold : Time.unscaledTime >= limit)
            {
                Test.Fail(check, $"no deal within {DealLimitSec:F0} s; P{talker} is in {Wizard(talker).fsm.currentStateName}");
                yield break;
            }
            if (name == "Collector")
            {
                var well = SceneThings.One<RelicWell>();
                if (well == null) { Test.Fail(check, "it has no well"); yield break; }
                LootManager.DropItem(well.transform.position, 1, WellRelic, false, 0f);
                bool paid = false;
                well.collectRelicEventHandler += _ => paid = true;
                yield return Until("well", DealLimitSec + 5f, () => paid || Time.unscaledTime >= limit);
                // The gold lies around the well, and somebody has to pick it up.
                PlaceEverywhere(Wizard(talker), (Vector2)well.transform.position + InFront);
            }
            if (nextFloor) yield return Load(Floors[_floorsLoaded++ % Floors.Length]);
            if (how == "unheard-floor")
            {
                GoldBalance.TellAgain(); // as the run that a guest gets who is back
                Diagnostics.SyncRecorder.PurseApart(0, begins: false);
            }
            if (how.StartsWith("un") && (nextFloor || how == "unanswered")) NpcOwnershipPatch.AnswerAgain(1, isBack: true);
            yield return Wait(SettleSec);

            yield return Compare(before, guestBefore, Seen);
            string changed = string.Join("; ", _change.Select(c => c.Key + ": " + c.Value).ToArray());
            var wrong = _apart.Select(d => d.Key + ": " + d.Value).ToList();
            string? missing = WhatIsMissing(name, talker, how, before);
            if (missing != null) wrong.Add($"{missing} on the host, where this changed: {changed}");
            if (name == "Tailor" && !how.StartsWith("spent"))
            {
                yield return Order("altered " + talker);
                yield return Wait(SettleSec);
            }
            if (wrong.Count == 0) Test.Pass(check, changed);
            else Test.Fail(check, string.Join("; ", wrong.ToArray()));
        }

        // Null if the deal did on the host what it is for.
        private static string? WhatIsMissing(string name, int talker, string how, string before)
        {
            if (name == "Tailor" && how.StartsWith("spent"))
                return OutfitUpgrade.On(Wizard(talker)) ? "a better outfit" : Player.goldWallet.balance != StartGold - 250 ? $"{Player.goldWallet.balance} gold" : null;
            if (name == "Banker" && how != "token")
            {
                int left = how == "coin" ? Coin : how == "unheard-floor" ? StartGold : 0, got = Platinum(Look()) - Platinum(before);
                return Player.goldWallet.balance != left || got != _pays ? $"{Player.goldWallet.balance} gold left, {got} platinum; not {left} and {_pays}" : null;
            }
            var wizard = Wizard(talker);
            bool token = how == "token";
            if (token && name != "Collector" && wizard.inventory.ContainsItem("Token" + name)) return "the token is still there";
            int gold = Player.goldWallet.balance;
            switch (name)
            {
                case "Doctor":
                    if (Look().Contains(Line(before, "doctor|"))) return "the doctor did not think";
                    string p = $"P{talker}.";
                    int relics = Count(Look(), p + "relics|") - Count(before, p + "relics|") + (token ? 1 : 0);
                    int arcana = Count(Look(), p + "arcana|", " none") - Count(before, p + "arcana|", " none");
                    if (how == "group" && !InGroup(wizard, DiscountGroupItem.staticID, DoctorDiscount.staticID)) return "the relic did not join the group";
                    return relics < 1 ? "no relic from the doctor" : arcana != (token ? 0 : 1) ? $"{arcana} arcana gone" : null;
                case "Banker": return gold != 0 ? $"{gold} gold left" : Look().Contains(Line(before, "platinum|")) ? "no platinum" : null;
                case "Tailor": return !OutfitUpgrade.On(wizard) ? "no better outfit" : gold != StartGold - (token ? 0 : OutfitUpgrade.GoldCost) ? $"{gold} gold" : null;
                default: return gold <= StartGold ? $"{gold} gold" : null;
            }
        }

        private const string AsksThePrice = "the banker trades on this screen only, for what he pays";

        /// <summary>What the game's own banker pays for this much gold. Nothing is left of the trade, and with nobody at that
        /// banker the mod does not tell the others of it.</summary>
        private static int GamePays(int gold)
        {
            var banker = SceneThings.One<BankerNpc>();
            var line = DialogManager.dialogDict[(string)AccessTools.Field(typeof(Npc), "myDialogID").GetValue(banker)];
            int purse = Player.goldWallet.balance, platinum = Player.platWallet.balance;
            int level = GameController.levelPlat, total = GameController.totalPlat, index = line.CurrentIndex;
            var traded = Traverse.Create(banker).Field("goldTraded");
            bool was = traded.GetValue<bool>();
            Player player = banker.player;
            try
            {
                banker.player = null;
                Player.goldWallet.balance = gold;
                Diagnostics.SyncRecorder.StepApart(AsksThePrice, more: "cos/" + BankersJoy);
                AccessTools.Method(typeof(BankerNpc), "TradeGold").Invoke(banker, new object[] { false });
                Diagnostics.SyncRecorder.StepOver(AsksThePrice);
                return GameController.totalPlat - total;
            }
            finally
            {
                banker.player = player;
                traded.SetValue(was);
                line.CurrentIndex = index;
                Player.goldWallet.balance = purse;
                Player.platWallet.balance = platinum;
                GameController.levelPlat = level;
                GameController.totalPlat = total;
            }
        }

        private static int Platinum(string look) => int.Parse(Line(look, "platinum|").Trim().Split(' ')[1]);

        private static bool InGroup(Player wizard, string group, string relic) =>
            wizard.inventory.itemDict.TryGetValue(group, out Item item) && RunRestore.PartsOf(item)!.ContainsItem(relic);

        private static int Count(string look, string start, string end = "") =>
            look.Split('\n').Count(l => l.StartsWith(start) && l.EndsWith(end));

        private static string Line(string look, string start) => look.Split('\n').First(l => l.StartsWith(start), "the line " + start) + "\n";

        private IEnumerator ClearOfEnemies(Npc npc)
        {
            float clearSince = Time.unscaledTime, next = 0f;
            yield return Until("no-enemy-near-the-npc", 60f, () =>
            {
                var near = LivingEnemies().Where(e => Vector2.Distance(e.transform.position, npc.transform.position) < EnemyFree).ToList();
                if (near.Count > 0) clearSince = Time.unscaledTime;
                if (near.Count > 0 && Time.unscaledTime >= next)
                {
                    next = Time.unscaledTime + 0.5f;
                    foreach (var enemy in near.Where(e => e.gameObject.activeInHierarchy)) enemy.health.TakeDamage(new AttackInfo { skillID = "RoomNpcsTest", damage = Deadly });
                }
                return Time.unscaledTime - clearSince >= SameSec;
            });
        }

        protected override void Judge(bool isHost)
        {
            if (isHost) return;
            Test.Pass("followed", $"{_order} orders");
            // Else tailor-broken has lost nothing.
            if (_unsaid > 0) Test.Pass("claim-lost", $"{_unsaid} configs never reached the host");
            else Test.Fail("claim-lost", "the guest had said nothing of its better outfit when the line was cut");
            // Else tailor-spent-floor has not tried what it is for.
            if (_refusedInLoad == 1) Test.Pass("refused-in-load", "one refusal came while a floor was loading");
            else Test.Fail("refused-in-load", $"{_refusedInLoad} refusals came while a floor was loading, not 1");
        }
    }
}
#endif
