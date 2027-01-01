#if DEBUG
using System;
using System.Collections;
using System.Globalization;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // room-npcs, two at one person. The game lets only one wizard talk to somebody at a time. In the mod every player talks on the own screen, so both can stand
    // in the same talk. Each presses until the next answer closes the deal and waits there; then both give it by one clock, as in both-at-once.
    //   doctor-both         both have a relic for an arcana
    //   banker-both         300 gold are there once: they are paid for once, and the guest gives back what its own screen had paid it
    //   tailor-both         150 gold, enough for one: one outfit is better, on both screens the same, and 50 gold are left
    //   tailor-guest-first  the host answers 0.3 s later, when the gold is gone: it gets nothing.
    //                       Without the fix (OutfitUpgrade.TradePrefix returns true at once): both outfits are better, for the price of one
    //   shuffler-both       one of them plays: one arcana is paid, and the cards are the same for the same wizard
    //   shuffler-host-talks, shuffler-guest-talks   the other one begins while this one still stands in its talk and presses nothing: the talk ends by itself.
    //                       Without the fix (CardShuffleSync.EndOwnTalk returns at once): "still stands in its talk"
    // Left out: the banker with the guest first. There the game itself looks at the purse with the last answer.
    internal sealed partial class RoomNpcsProof
    {
        private const int ForOne = 150; // gold for the tailor
        private const float GoSec = 0.7f;      // until then the order has reached the guest
        private const float LateSec = 0.3f;    // the host has heard of the guest's deal by then
        private const float NeverSec = -1f;
        private const float HeldLimitSec = 30f, FreeLimitSec = 20f;
        private const float AnsweredSec = 0.2f;
        private const float Beside = 0.4f;

        // Both screens.
        private bool _together;
        private DateTime _goAt = DateTime.MaxValue, _pressAt = DateTime.MaxValue;

        // The line whose answer closes the deal, for a wizard without a token.
        private static int DealLine(string name) => name == "Tailor" ? 4 : name == "Shuffler" ? 3 : 2;

        private bool AtTheDeal => _together && _npc != null && RunChoiceSync.IsOpen(_npc) && _npc.CurrentDialogIndex == DealLine(_name);

        private bool Holds => AtTheDeal && DateTime.UtcNow < _pressAt;

        private void CarryTogether(string[] words)
        {
            if (words[0] == "together")
            {
                _talker = InputCapture.LocalSlot;
                _together = true;
                _goAt = _pressAt = DateTime.MaxValue;
                return;
            }
            _goAt = new DateTime(long.Parse(words[1]), DateTimeKind.Utc); // go <start> <the host's> <the guest's>
            long mine = long.Parse(words[2 + InputCapture.LocalSlot]);
            _pressAt = mine == 0 ? DateTime.MaxValue : new DateTime(mine, DateTimeKind.Utc);
        }

        // Every frame.
        private void TalkTogether()
        {
            if (Holds)
            {
                GameUI.dialogManager.EndGhostWrite(); // else the answer only shows the rest of the line
                _nextPress = 0f;
            }
            if (_talker < 0 || Wizard(_talker) == null) return; // gone while the floor changes
            // Nobody asks a second time.
            if (_goAt != DateTime.MaxValue && (DateTime.UtcNow - _goAt).TotalSeconds > AnsweredSec && Wizard(_talker).fsm.currentStateName != "Paused") _stop = true;
        }

        private static string LookOfCards()
        {
            var npc = Find("Shuffler");
            if (npc == null) return "";
            T Get<T>(string field) => (T)AccessTools.Field(typeof(ShufflerNpc), field).GetValue(npc);
            var player = Get<Player>("shuffledPlayer");
            string cards = string.Join(" ", Get<SkillStoreItem[]>("skillItems").Select(card => card == null ? "taken"
                : card.skillID + "@" + (card.transform.position.x - npc.transform.position.x).ToString("F1", CultureInfo.InvariantCulture)).ToArray());
            return $"shuffler|for {(player == null ? "nobody" : "P" + player.playerID)}, open {Get<bool>("pickingInProgress")}, {cards}\n";
        }

        // -- Host --------------------------------------------------------------------------------

        private static bool _bothDeal;

        private static void TradeSettled(bool __result)
        {
            if (_bothDeal && !__result) Diagnostics.SyncRecorder.DealRefused(1, BankersJoy);
        }

        private static void WorkSettled(FloorRequest __1, bool __result)
        {
            if (_bothDeal && !__result && __1.Kind == FloorRequestKind.Tailor) Diagnostics.SyncRecorder.DealRefused(1, TailorsSparkle);
        }

        private IEnumerator AllTogether()
        {
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(NpcOwnershipPatch), "SettleBankerTrade"), postfix: new HarmonyMethod(typeof(RoomNpcsProof), nameof(TradeSettled)));
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(FloorLootSync), "Fulfil"), postfix: new HarmonyMethod(typeof(RoomNpcsProof), nameof(WorkSettled)));
            _bothDeal = true;
            yield return Together("Doctor", "both", 0f, 0f);
            yield return Together("Banker", "both", 0f, 0f);
            yield return Together("Tailor", "both", 0f, 0f);
            yield return Together("Tailor", "guest-first", LateSec, 0f);
            yield return Together("Shuffler", "both", 0f, 0f);
            yield return Together("Shuffler", "host-talks", NeverSec, 0f);
            yield return Together("Shuffler", "guest-talks", 0f, NeverSec);
            _bothDeal = false;
        }

        private IEnumerator Together(string name, string how, float host, float guest)
        {
            string check = $"npc.{name.ToLowerInvariant()}-{how}";
            yield return FloorWith(name, check);
            Npc? npc = _here;
            if (npc == null) yield break;
            int gold = name == "Tailor" ? ForOne : StartGold;
            yield return Order($"ready {name} {gold}");
            if (name == "Banker") _pays = GamePays(gold);
            for (int slot = 0; slot < Wizards; slot++)
                PlaceEverywhere(Wizard(slot), (Vector2)npc.transform.position + InFront + (slot == 0 ? -Beside : Beside) * Vector2.right);
            yield return Wait(SettleSec);
            string before = Look(), guestBefore = _guestLook;

            yield return Order("together");
            float limit = Time.unscaledTime + HeldLimitSec;
            yield return Until("both-at-the-deal", HeldLimitSec + 5f, () => AtTheDeal && _guestHeld || Time.unscaledTime >= limit);
            if (!AtTheDeal || !_guestHeld)
            {
                Test.Fail(check, $"nothing was tested: not both came as far as the deal (host {AtTheDeal}, guest {_guestHeld})");
                yield return Order("stop");
                yield break;
            }
            DateTime start = DateTime.UtcNow.AddSeconds(GoSec);
            string At(float after) => after < 0f ? "0" : start.AddSeconds(after).Ticks.ToString();
            yield return Order($"go {start.Ticks} {At(host)} {At(guest)}");
            limit = Time.unscaledTime + FreeLimitSec;
            bool CardsLie() => name != "Shuffler" || AccessTools.Field(typeof(ShufflerNpc), "pickingInProgress").GetValue(npc).Equals(true);
            yield return Until("both-are-through", FreeLimitSec + 5f, () => TalkOver && _guestDone && CardsLie() || Time.unscaledTime >= limit);
            string stuck = (TalkOver ? "" : "the host still stands in its talk; ") + (_guestDone ? "" : "the guest still stands in its talk; ") + (CardsLie() ? "" : "no cards lie open; ");
            yield return Wait(SettleSec);

            yield return Compare(before, guestBefore, look => look);
            string changed = string.Join("; ", _change.Select(c => c.Key + ": " + c.Value).ToArray());
            var wrong = _apart.Select(d => d.Key + ": " + d.Value).ToList();
            int first = host == guest ? -1 : guest < 0f || host >= 0f && host < guest ? 0 : 1; // -1: either
            string? missing = WhatBothMiss(name, first, before);
            if (missing != null) wrong.Add($"{missing} on the host, where this changed: {changed}");
            if (stuck != "") wrong.Insert(0, stuck.TrimEnd(' ', ';'));
            if (wrong.Count == 0) Test.Pass(check, changed);
            else Test.Fail(check, string.Join("; ", wrong.ToArray()));
        }

        // Null if both deals together did on the host what they are for.
        private static string? WhatBothMiss(string name, int first, string before)
        {
            string now = Look();
            int Fewer(int slot) => Count(now, $"P{slot}.arcana|", " none") - Count(before, $"P{slot}.arcana|", " none");
            switch (name)
            {
                case "Doctor":
                    for (int slot = 0; slot < Wizards; slot++)
                    {
                        int relics = Count(now, $"P{slot}.relics|") - Count(before, $"P{slot}.relics|");
                        if (relics < 1 || Fewer(slot) != 1) return $"P{slot} has {relics} relics more and {Fewer(slot)} arcana less";
                    }
                    return null;
                case "Banker":
                    int got = Platinum(now) - Platinum(before);
                    return Player.goldWallet.balance != 0 || got != _pays ? $"{Player.goldWallet.balance} gold left, {got} platinum; not 0 and {_pays}" : null;
                case "Tailor":
                    var better = Enumerable.Range(0, Wizards).Where(slot => OutfitUpgrade.On(Wizard(slot))).ToArray();
                    int left = Player.goldWallet.balance;
                    return better.Length != 1 || first >= 0 && better[0] != first || left != ForOne - OutfitUpgrade.GoldCost
                        ? $"a better outfit for {(better.Length == 0 ? "nobody" : string.Join("+", better.Select(slot => "P" + slot).ToArray()))} and {left} gold" : null;
                default:
                    int plays = Line(now, "shuffler|").StartsWith("shuffler|for P0") ? 0 : 1;
                    return first >= 0 && plays != first || Fewer(plays) != 1 || Fewer(1 - plays) != 0
                        ? $"P{plays} plays, P0 has {Fewer(0)} and P1 {Fewer(1)} arcana less" : null;
            }
        }
    }
}
#endif
