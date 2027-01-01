using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The card shuffler takes an arcana or its token, shuffles five cards and lets the same wizard keep
    // two. The game rolls which arcana is taken and where the cards end up. Here the host does,
    // for every wizard, and tells the guests; each screen then plays the game's own animation.
    //
    // A guest's dialogue runs on its own screen and only asks the host to begin. The cards are shelves:
    // StoreStockSync shows the same ones everywhere and the host carries out each pick as a purchase.
    // Wire format: CardShuffleWire.
    [ModFeature]
    internal static class CardShuffleSync
    {
        private const string TokenId = "TokenShuffler";
        private const float SamePlace = 0.5f;
        private const float AnswerSec = 2f;
        private const int StepOfRoll = 5; // where the coroutine has the game shuffle the places

        private static readonly Type Shuffling = AccessTools.Inner(typeof(ShufflerNpc), "<ShuffleCards>c__Iterator0");
        private static readonly FieldInfo Step = AccessTools.Field(Shuffling, "$PC");
        private static readonly FieldInfo Owner = AccessTools.Field(Shuffling, "$this");
        private static readonly MethodInfo Begin = AccessTools.Method(typeof(ShufflerNpc), "InitCardShuffle");
        private static readonly MethodInfo Selected = AccessTools.Method(typeof(ShufflerNpc), "OnCardSelected");
        private static readonly FieldInfo Items = AccessTools.Field(typeof(ShufflerNpc), "skillItems");
        private static readonly FieldInfo Places = AccessTools.Field(typeof(ShufflerNpc), "localSpawnVectors");
        private static readonly FieldInfo Targets = AccessTools.Field(typeof(ShufflerNpc), "shuffledVectors");
        private static readonly FieldInfo Centre = AccessTools.Field(typeof(ShufflerNpc), "currentPosition");
        private static readonly FieldInfo Initiated = AccessTools.Field(typeof(ShufflerNpc), "cardShuffleInitiated");
        private static readonly FieldInfo InProgress = AccessTools.Field(typeof(ShufflerNpc), "shufflingInProgress");
        private static readonly FieldInfo Picking = AccessTools.Field(typeof(ShufflerNpc), "pickingInProgress");
        private static readonly FieldInfo Picks = AccessTools.Field(typeof(ShufflerNpc), "pickCounter");
        private static readonly FieldInfo AllowedPicks = AccessTools.Field(typeof(ShufflerNpc), "allowedPickCount");
        private static readonly FieldInfo HasToken = AccessTools.Field(typeof(ShufflerNpc), "playerHasToken");
        private static readonly FieldInfo Wizard = AccessTools.Field(typeof(ShufflerNpc), "shuffledPlayer");

        // The host's order for each shuffler that has begun, on every instance.
        private static readonly Dictionary<ShufflerNpc, byte[]> _orders = new Dictionary<ShufflerNpc, byte[]>();

        private static bool _beginning; // host: InitCardShuffle runs
        private static string _paid = "";

        private static readonly List<CardShuffleNews> _news = new List<CardShuffleNews>(); // guest, in order of arrival
        private static CardShuffleNews? _showing; // guest: InitCardShuffle runs with the host's result
        private static ShufflerNpc? _asked;       // guest: waits for the host's answer
        private static float _askedAt;

        private static bool IsGuest => NetManager.IsConnected && !NetManager.IsHost;

        private static void Init(BepInEx.Configuration.ConfigFile cfg)
        {
            NetManager.Handle(MsgType.CardShuffle, (from, data) =>
            {
                if (NetManager.IsHost) HostAsked(from, data);
                else GuestReceive(CardShuffleWire.Read(data));
            });
            Pump.Add(671, "card shuffler", () => GuestTick()); // after "store stock", which sets up the cards
            WorldReplay.Served += (connId, slot) => SendAllTo(slot);
        }

        private static void Patch(Harmony h)
        {
            GoneThings.Sweep(_orders, (shuffler, _) => shuffler == null);
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(CardShuffleSync), name);
            h.Patch(Begin, prefix: Own(nameof(BeginPrefix)), finalizer: Own(nameof(BeginFinalizer)));
            h.Patch(AccessTools.Method(Shuffling, "MoveNext"), prefix: Own(nameof(StepPrefix)), postfix: Own(nameof(StepPostfix)));
            h.Patch(AccessTools.Method(typeof(Player), "GetRandomStandardSkill"),
                prefix: Own(nameof(PaymentPrefix)), postfix: Own(nameof(PaymentPostfix)));
            h.Patch(Selected, postfix: Own(nameof(SelectedPostfix)));
        }

        // The wizard, or what it made, went with its floor, and nobody asks for it again. Named here it would stay in memory with all that hangs on it.
        private static void ForgetGone()
        {
            if (_asked == null) _asked = null; // Unity's null
        }

        private static void OnSessionEnd()
        {
            _orders.Clear();
            _news.Clear();
            _asked = null;
        }

        // Host, before the scene change is relayed.
        internal static void LeaveFloor()
        {
            _orders.Clear();
            if (NetManager.IsHost)
                NetManager.SendMsg(MsgType.CardShuffle, CardShuffleWire.Write(new CardShuffleNews { Kind = CardShuffleKind.NewFloor }));
        }

        // ---- the game's own code ----

        private static bool BeginPrefix(ShufflerNpc __instance)
        {
            if (IsGuest && _showing == null)
            {
                NetManager.SendMsg(MsgType.CardShuffle, new byte[0]);
                // As if it had begun: another press must not open the dialogue again.
                InProgress.SetValue(__instance, true);
                _asked = __instance;
                _askedAt = Time.unscaledTime;
                return false;
            }
            _beginning = NetManager.IsHost;
            _paid = "";
            return true;
        }

        private static void BeginFinalizer(ShufflerNpc __instance, Exception? __exception)
        {
            if (!_beginning) return;
            _beginning = false;
            if (__exception != null) return;
            _orders[__instance] = RandomOrder();
            CardShuffleNews news = Describe(__instance);
            news.Paid = _paid;
            NetManager.SendMsg(MsgType.CardShuffle, CardShuffleWire.Write(news));
            Plugin.Log.LogInfo($"[Shuffler] Slot {news.Slot} plays for {(news.Token ? "the token" : _paid)}, " +
                               $"cards go to {string.Join(",", Array.ConvertAll(news.Order, p => p.ToString()))}");
        }

        // The arcana that is taken as payment.
        private static bool PaymentPrefix(Player __instance, ref Player.SkillState? __result)
        {
            if (_showing == null) return true;
            __result = _showing.Paid == "" ? null : Carried(__instance, _showing.Paid);
            return false;
        }

        private static void PaymentPostfix(Player.SkillState? __result)
        {
            if (_beginning && __result != null) _paid = __result.skillID;
        }

        private static Player.SkillState? Carried(Player wizard, string id)
        {
            if (wizard.stockSkill != null && wizard.stockSkill.skillID == id) return wizard.stockSkill;
            foreach (var skill in wizard.assignedSkills)
                if (skill != null && skill.skillID == id) return skill;
            return null;
        }

        private static void StepPrefix(object __instance, out bool __state) => __state = (int)Step.GetValue(__instance) == StepOfRoll;

        // The game has just shuffled the places; put the host's order in.
        private static void StepPostfix(object __instance, bool __state)
        {
            if (!__state) return;
            var npc = (ShufflerNpc)Owner.GetValue(__instance);
            if (!_orders.TryGetValue(npc, out byte[] order)) return;
            var targets = (Vector2[])Targets.GetValue(npc);
            for (int i = 0; i < targets.Length; i++) targets[i] = PlaceOf(npc, order[i]);
        }

        private static void SelectedPostfix(ShufflerNpc __instance)
        {
            if (!NetManager.IsHost) return;
            Vector2 at = __instance.transform.position;
            NetManager.SendMsg(MsgType.CardShuffle,
                CardShuffleWire.Write(new CardShuffleNews { Kind = CardShuffleKind.Pick, X = at.x, Y = at.y }));
        }

        private static Vector2 PlaceOf(ShufflerNpc npc, int place) =>
            (Vector2)Centre.GetValue(npc) + ((Vector2[])Places.GetValue(null))[place];

        // ---- host ----

        private static byte[] RandomOrder()
        {
            var order = new byte[CardShuffleNews.Cards];
            for (int i = 0; i < order.Length; i++)
            {
                int other = UnityEngine.Random.Range(0, i + 1);
                order[i] = order[other];
                order[other] = (byte)i;
            }
            return order;
        }

        private static CardShuffleNews Describe(ShufflerNpc npc)
        {
            Vector2 at = npc.transform.position;
            return new CardShuffleNews
            {
                Kind = CardShuffleKind.Shuffle, X = at.x, Y = at.y,
                Slot = (byte)((Player)Wizard.GetValue(npc)).playerID,
                Token = (bool)HasToken.GetValue(npc),
                Picks = (byte)(int)Picks.GetValue(npc),
                Order = _orders[npc]
            };
        }

        private static void SendAllTo(int slot)
        {
            foreach (var npc in _orders.Keys)
            {
                if (npc == null || (Player)Wizard.GetValue(npc) == null) continue;
                CardShuffleNews news = Describe(npc);
                news.Over = true;
                NetManager.SendToSlot(slot, MsgType.CardShuffle, CardShuffleWire.Write(news));
            }
        }

        private static void HostAsked(int slot, byte[] data)
        {
            if (data.Length != 0) throw new InvalidDataException("a request to play carries nothing");
            Player? wizard = WizardOf(slot);
            string? refusal = wizard == null ? "no wizard" : Play(wizard);
            if (refusal != null) ThrottledLog.Info("shuffler", $"[Shuffler] Slot {slot} may not play: {refusal}", burst: 5);
        }

        // The checks of the game's dialogue. Null when the shuffle has begun.
        private static string? Play(Player wizard)
        {
            var npc = FloorLootSync.NpcNear<ShufflerNpc>(wizard);
            if (npc == null) return "not at the shuffler";
            if ((bool)Initiated.GetValue(npc)) return "already played";
            if (Array.Exists((SkillStoreItem[])Items.GetValue(npc), card => card == null)) return "cards are missing";
            bool token = wizard.inventory.ContainsItem(TokenId);
            if (!token && wizard.GetRandomStandardSkill(true, true) == null) return "nothing to pay with";

            // The host's own wizard may be talking to it.
            Player talking = npc.player;
            npc.player = wizard;
            HasToken.SetValue(npc, token);
            try { Begin.Invoke(npc, null); }
            finally { npc.player = talking; }
            EndOwnTalk(npc);
            return null;
        }

        // This screen's own player was still talking to the shuffler as somebody else's cards began. It takes no answer then until the last card is
        // gone, and the wizard would stand in the talk that long. The game never has two there: only one of them can be asked at a time.
        private static void EndOwnTalk(ShufflerNpc npc)
        {
            if (!RunChoiceSync.IsOpen(npc)) return;
            npc.playerLeavingDialog = true; // the game ends the talk in the next Npc.Update
            Plugin.Log.LogInfo("[Shuffler] The own talk ends: somebody else plays");
        }

        private static Player? WizardOf(int slot)
        {
            var wizards = GameController.playerScripts;
            return wizards != null && slot < wizards.Length ? wizards[slot] : null;
        }

        // ---- guest ----

        private static void GuestReceive(CardShuffleNews news)
        {
            if (news.Kind == CardShuffleKind.NewFloor)
            {
                _news.Clear();
                _orders.Clear();
            }
            else _news.Add(news);
            _shufflers.Soon();
        }

        // News waits as long as the cards still turn here.
        private static readonly SharedSearch<ShufflerNpc> _shufflers = new SharedSearch<ShufflerNpc>(() => UnityEngine.Object.FindObjectsOfType<ShufflerNpc>());

        private static void GuestTick()
        {
            if (_asked != null && Time.unscaledTime - _askedAt > AnswerSec)
            {
                InProgress.SetValue(_asked, false);
                _asked = null;
            }
            if (_news.Count == 0 || !IsGuest || !FloorLootSync.GuestFloorReady) return;
            _shufflers.Frame(Time.unscaledTime);
            var shufflers = _shufflers.Look(Time.unscaledTime);
            for (int i = 0; i < _news.Count; i++)
                if (CardShuffleNews.IsNext(_news, i, SamePlace) && ShowAt(shufflers, i)) return;
        }

        private static bool ShowAt(ShufflerNpc[] shufflers, int at)
        {
            CardShuffleNews next = _news[at];
            foreach (var npc in shufflers)
            {
                if (Vector2.Distance(npc.transform.position, new Vector2(next.X, next.Y)) > SamePlace) continue;
                if (next.Kind == CardShuffleKind.Pick && (bool)InProgress.GetValue(npc)) return false; // still shuffling here
                if ((Vector2)Centre.GetValue(npc) != (Vector2)npc.transform.position) return false;     // not started yet
                _news.RemoveAt(at);
                Show(npc, next);
                return true;
            }
            return false;
        }

        private static void Show(ShufflerNpc npc, CardShuffleNews news)
        {
            Player? wizard = WizardOf(news.Kind == CardShuffleKind.Pick ? NetManager.OwnSlot : news.Slot);
            if (news.Kind == CardShuffleKind.Pick)
            {
                Selected.Invoke(npc, new object?[] { wizard, null }); // uses neither of them
                return;
            }
            _asked = null;
            _orders[npc] = news.Order;
            if (news.Over || wizard == null) { ShowResult(npc, news, wizard); return; }

            Player talking = npc.player;
            npc.player = wizard;
            HasToken.SetValue(npc, news.Token);
            _showing = news;
            try { Begin.Invoke(npc, null); }
            finally
            {
                _showing = null;
                npc.player = talking;
            }
            EndOwnTalk(npc);
            Plugin.Log.LogInfo($"[Shuffler] Showing the shuffle for slot {news.Slot}");
        }

        // What the coroutine leaves behind, for a guest that was not there.
        private static void ShowResult(ShufflerNpc npc, CardShuffleNews news, Player? wizard)
        {
            bool open = news.Picks < (int)AllowedPicks.GetValue(npc);
            Initiated.SetValue(npc, true);
            Wizard.SetValue(npc, wizard);
            Picks.SetValue(npc, (int)news.Picks);
            InProgress.SetValue(npc, false);
            Picking.SetValue(npc, open);
            var cards = (SkillStoreItem[])Items.GetValue(npc);
            for (int i = 0; open && i < cards.Length; i++)
            {
                if (cards[i] == null) continue; // sold
                cards[i].transform.position = PlaceOf(npc, news.Order[i]);
                cards[i].SetAllowedPlayerID(news.Slot);
                cards[i].overheadPromptHeight = 2.25f;
                cards[i].SetPromptTriggerStatus(true);
                cards[i].SetLightStatus(true);
                cards[i].anim.Play("Unflip", -1, 0f);
            }
            Plugin.Log.LogInfo($"[Shuffler] Showing the result for slot {news.Slot}, {news.Picks} taken");
        }
    }
}
