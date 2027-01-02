#if DEBUG
using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;
using Object = UnityEngine.Object;

namespace WolMultiplayer.AutoTest
{
    // floor-places (3 instances): places on a floor that no other scenario names. The tokens that make the game build two of
    // them lie in the bag of slot 1, as in a real run; the host loads floors until one has the room.
    //   the cursed merchant's room   the same relics on every screen. A guest buys one, and the others are gone for everybody
    //   the shortcut portals         open at the room once somebody has come near, on every screen, one at each end. The host waits
    //                                at the start, where one opens under it: everybody is taken to the room, behind a fade that comes at once on every screen. A guest
    //                                walks in, and everybody stands at the start. Then the host finds a shop, and the portal at the start leads there.
    //                                Slot 2 drops out and comes back, and has them too, that one leading to the shop. Without ShowWayBack (RunNumbersSync) it would
    //                                lead to the room there: a newcomer finds the places in the order of their kinds, and the room is the last kind.
    //                                Later slot 2 is dead when the guest walks in: it stays where it fell, and the others go
    //   the pinata                   hit by a guest without the token it falls over, gets up unhurt and says something, and
    //                                nobody is held. Without EnemyScaling.AfterGettingUp it stands there hurt with three or four wizards, whose enemies have more health
    //                                than the game gives them. With the token it bursts at the first blow, and the token is gone
    //   the debt                     of the loan relic: coins that the host picks up pay it off, and what is left over goes into the
    //                                purse, by the same amounts on every screen
    //   the last boss's hall         five arcana for sale, the same on every screen. A guest buys one and the host another.
    //                                The host asks the person who starts the run over, pays alone, and all stand on its first floor
    // One line per place and side for the coverage list: interaction.<name>-<host or guest>.
    [Scenario("floor-places")]
    internal sealed class FloorPlacesProof : EndingRun
    {
        private const int Buyer = 1, Returner = 2;
        private const int Gold = 2000;
        private const int Cards = 5;
        private const float NearStart = 6f, AtPortal = 2.5f, BesidePortal = 4f, SamePlace = 1f;
        private const float Inside = 1f; // a portal works a little above its place, and who walks stops short of the goal
        private const float PortalSec = 0.2f;
        // The purse and the debt after each coin, and the coins. The first is given, not picked up.
        private static readonly int[] Coins = { 0, 40, 50 }, PurseThen = { Gold, Gold, Gold + 30 }, DebtThen = { 60, 20, 0 };
        private const float ShownSec = 2f, SeenSec = 0.5f; // each amount stays longer than the news of it takes
        private const string LastBossName = "FinalBoss"; // without him beaten nobody starts the run over
        // The one step that can be played alone: it needs only a floor with the pinata.
        private const string GetsUp = "pinata-taunts";
        private static readonly string[] Alone = { "join", "start", "first-floor", "pinata-token", "pinata-room", "pinata-no-token", GetsUp, "leave" };
        public override Func<IEnumerable<string>> StepNames => () => new[] { GetsUp };
        public override string WhyNotOften => "its steps follow each other on the floors of one run";

        private const string CursedToken = "TokenCursed", PinataToken = "TokenPinata";

        private static readonly System.Reflection.FieldInfo LoanAmount = AccessTools.Field(typeof(BankLoan), "loanAmount");

        private string _wanted = "";
        private int _left; // shelves before a purchase
        private int _price;
        private int _platinum;
        private int _coin;
        private string _cursed = "";
        private Vector2 _fellAt;

        public FloorPlacesProof(IScenarioHost host) : base(host, "floor-places", players: 3, totalLimitSec: 1110f)
        {
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(SpawnPortal), "Spawn"), postfix: new HarmonyMethod(typeof(FloorPlacesProof), nameof(PortalShown)));
            Steps = new[]
            {
                new Step("join", 100f, Join),
                new Step("start", 80f, now => InOwnRoom(_start, now)),
                new Step("first-floor", 90f, now => NextFloor(now) && SameFloor("", now)),
                new Step("cursed-token", 20f, now => Token(PinataToken, CursedToken, now)),
                new Step("cursed-room", 200f, now => FloorWith(CursedShelves().Length > 0, now) && SameFloor(Goods(CursedShelves()), now)),
                new Step("shortcut-opens", 30f, ShortcutOpens),
                new Step("shortcut", 40f, now => Shortcut(now)), // after it the portal at the start leads elsewhere, which only who saw it knows
                new Step("shop-found", 30f, ShopFound),
                new Step("drop-and-return", 90f, DropAndReturn),
                new Step("cursed-buy", 40f, BuyCursed, needed: false),
                new Step("one-dies", 30f, OneDies),
                new Step("shortcut-with-dead", 40f, now => Shortcut(now)),
                new Step("pinata-token", 20f, now => Token(CursedToken, PinataToken, now)),
                new Step("pinata-room", 200f, now => FloorWith(ThePinata() != null, now) && SameFloor("", now)),
                new Step("pinata-no-token", 20f, now => Token(PinataToken, "", now)),
                new Step(GetsUp, 40f, Taunts, needed: false),
                new Step("pinata-token-again", 20f, now => Token("", PinataToken, now)),
                new Step("pinata-bursts", 40f, Bursts, needed: false),
                new Step("debt", 40f, PayDebt, needed: false),
                new Step("last-hall", 90f, LastHall),
                new Step("last-hall-guest", 40f, now => BuyCard(Buyer, now), needed: false),
                new Step("last-hall-host", 40f, now => BuyCard(0, now), needed: false),
                new Step("start-over", 90f, StartOver, needed: false),
                new Step("leave", 25f, Leave),
            };
            // On every screen alike, as they go through the steps together.
            if (Test.OnlySome && Test.StepsAreThere(StepNames()) && Test.Wants(GetsUp)) Steps = Steps.Where(step => Alone.Contains(step.Name)).ToArray();
        }

        protected override bool MayBeOffline => base.MayBeOffline || StepName == "drop-and-return";

        protected override void BeforeRun()
        {
            SaveSandbox.GivePlatinum(GameDataManager.gameData, SaveSandbox.AdvancedPlatinum);
            GameDataManager.gameData.gameStats.EnemyDefeated(LastBossName);
            GameDataManager.Save(false, false);
        }

        protected override void StepBegins()
        {
            _platinum = Player.platWallet != null ? Player.platWallet.balance : 0;
            _wanted = "";
            _left = -1;
            _coin = -1;
            ExitPortalSync.LongestLook = 0f;
        }

        private void Covered(string name, int slot, string detail)
        {
            if (_isHost && !_ownDone) _host.Pass($"interaction.{name}-{(slot == 0 ? "host" : "guest")}", detail);
        }

        // -- Floors ---------------------------------------------------------------------------------

        private bool Token(string old, string next, float now)
        {
            Player buyer = Wizard(Buyer)!;
            if (_isHost && Once(now, 1f))
            {
                Player.goldWallet.balance = Gold;
                if (old != "" && buyer.inventory.ContainsItem(old)) buyer.inventory.RemoveItem(old, false, false);
                if (next != "") buyer.inventory.AddItem(next, false, true);
            }
            bool right = (old == "" || !buyer.inventory.ContainsItem(old)) && (next == "" || buyer.inventory.ContainsItem(next));
            return right && Steady(Relics(buyer) + " gold " + Player.goldWallet.balance, now);
        }

        // -- The cursed merchant and the shortcut ------------------------------------------------------

        private static ItemStoreItem[] CursedShelves() => SceneThings.All<ItemStoreItem>()
            .Where(s => s.cursedOnly && !s.usePlatinumCost && !string.IsNullOrEmpty(s.ID) && s.promptTrigger != null)
            .OrderBy(s => s.transform.position.y).ThenBy(s => s.transform.position.x).ToArray();

        private static string Goods(StoreItem[] shelves) => string.Join(" ", shelves
            .Select(s => (s is ItemStoreItem relic ? relic.ID : ((SkillStoreItem)s).skillID) + "=" + s.Cost).ToArray());

        private static Portal[] Portals() => SceneThings.All<Portal>()
            .OrderBy(p => p.transform.position.y).ThenBy(p => p.transform.position.x).ToArray();

        // At the door of the room, back to the start.
        private static Portal? AtRoom() => Portals().FirstOrDefault(p => Away(p.transform.position, Level.miscRoomPortalOutPosition) < 1f);

        private static float Away(Vector2 a, Vector2 b) => (a - b).magnitude;

        private static string Places() => $"found {Level.exitFound} {Level.itemStoreFound} {Level.skillStoreFound} {Level.miscRoomFound} portals " +
            string.Join(" ", Portals().Select(p => $"{(Vector2)p.transform.position}>{(Vector2)p.targetLocation}").ToArray());

        private bool ShortcutOpens(float now)
        {
            KeepPartyUnhurt();
            ItemStoreItem? shelf = CursedShelves().FirstOrDefault();
            if (_isHost && shelf != null && Once(now, 1f))
            {
                Place(Wizard(0)!, Level.startPosition);
                for (int slot = 1; slot < Players; slot++) Place(Wizard(slot)!, shelf.promptTrigger.bounds.center + (slot - 1) * Vector3.right);
            }
            Portal? portal = AtRoom();
            if (portal == null) return false;
            Vector2 door = portal.transform.position;
            // The host's wizard too, which only the portal can have taken there.
            if (LoadingScreen.loading || !AllWizards(p => !Paused(p) && Away(p.transform.position, door) < NearStart) || !Steady(Places(), now)) return false;
            FollowsAtOnce();
            if (!_ownDone && Portals().Length != 2) Wrong($"{Portals().Length} portals, not one at each end");
            return true;
        }

        // After the room, whose kind comes later than that of the shops.
        private bool ShopFound(float now)
        {
            KeepPartyUnhurt();
            CompassIndicatorTrigger[] shops = new[] { Compass.CompassIndicatorType.ItemMerchant, Compass.CompassIndicatorType.SpellMerchant }
                .Select(kind => Level.ctDict.TryGetValue(kind, out CompassIndicatorTrigger place) ? place : null).Where(place => place != null).ToArray()!;
            if (_isHost && Once(now, 1f))
            {
                CompassIndicatorTrigger? hidden = shops.FirstOrDefault(s => !s.revealed);
                if (hidden == null) { Wrong("nothing is tested: no shop that nobody has found yet"); return true; }
                hidden.Activate(false); // as if the wizard came near
            }
            if (!shops.Any(s => s.revealed) || !Steady(Places(), now)) return false;
            bool leadsToShop = Portals().Any(p => Away(p.transform.position, Level.startPosition) < NearStart
                && (Away(p.targetLocation, Level.itemStorePortalOutPosition) < SamePlace || Away(p.targetLocation, Level.skillStorePortalOutPosition) < SamePlace));
            if (!_ownDone && !leadsToShop) Wrong("the portal at the start does not lead to the shop");
            return true;
        }

        private bool DropAndReturn(float now)
        {
            KeepPartyUnhurt();
            if (!DropAndReconnect(now, Returner) || !Ready || !OnFloor || (_slot == Returner && _loads == _loadsBefore)) return false;
            return AtRoom() != null && Steady(Places() + " " + Goods(CursedShelves()), now);
        }

        private bool Shortcut(float now)
        {
            KeepPartyUnhurt();
            Portal? portal = AtRoom();
            if (portal == null) return false;
            Vector2 door = portal.transform.position;
            bool Near(Player p) => p.IsDead || Away(p.transform.position, Level.startPosition) < NearStart;
            if (AllWizards(Near)) _seenToo |= _seen;
            if (!_seenToo)
            {
                _seen |= Away(Wizard(Buyer)!.transform.position, door) < AtPortal;
                WalkAndInteract(door + Inside * Vector2.up, Buyer, now);
            }
            bool there = _seenToo && AllWizards(p => p.IsDead || (!Paused(p) && p.spriteRenderer.enabled && Near(p)));
            if (!Held(there && !LoadingScreen.loading, 2f, now)) return false;
            if (StepName == "shortcut") Covered("Portal", Buyer, "everybody is at the start");
            else if (!_ownDone)
            {
                Player fallen = Wizard(Returner)!;
                if (!fallen.IsDead) Wrong("the dead wizard is up again");
                else if (Away(fallen.transform.position, _fellAt) > SamePlace) Wrong($"the dead wizard went from {_fellAt} to {(Vector2)fallen.transform.position}");
            }
            return true;
        }

        // At the merchant's, far from where the portal leads.
        private bool OneDies(float now)
        {
            KeepPartyUnhurt();
            Portal? portal = AtRoom();
            if (portal == null) return false;
            Vector2 spot = (Vector2)portal.transform.position + BesidePortal * Vector2.right;
            if (_isHost && !Dead(Returner))
            {
                if (Away(Wizard(Returner)!.transform.position, spot) > StepAside) { if (Due(now)) Place(Wizard(Returner)!, spot); }
                else if (Once(now, 3f)) Fell(Returner);
            }
            if (!Held(Dead(Returner), 3f, now)) return false;
            _fellAt = Wizard(Returner)!.transform.position;
            return true;
        }

        private bool BuyCursed(float now)
        {
            KeepPartyUnhurt();
            ItemStoreItem[] shelves = CursedShelves();
            if (_wanted == "")
            {
                if (!Held(shelves.Length > 0, 1f, now)) return false;
                _wanted = shelves[0].ID;
                _price = shelves[0].Cost; // 0: the token is what it costs
            }
            bool has = Wizard(Buyer)!.inventory.ContainsItem(_wanted);
            if (!has)
            {
                ItemStoreItem? shelf = shelves.FirstOrDefault(s => s.ID == _wanted);
                if (shelf != null) BuyFrom(shelf, Buyer, now);
            }
            if (!has || shelves.Length > 0) return false;
            _cursed = _wanted;
            // The loan relic throws its gold down at once.
            Item bought = Wizard(Buyer)!.inventory.GetItem(_wanted);
            int balance = Gold - _price + (bought is BankLoan ? (int)LoanAmount.GetValue(bought) : 0);
            if (bought is BankLoan && Player.goldWallet.balance < balance) return false;
            if (!Steady($"{Relics(Wizard(Buyer)!)} gold {Player.goldWallet.balance}", now)) return false;
            if (!_ownDone && Player.goldWallet.balance != balance) Wrong($"{Player.goldWallet.balance} gold left instead of {balance}, the price was {_price}");
            Covered("CursedStore", Buyer, _wanted);
            return true;
        }

        // -- The debt --------------------------------------------------------------------------------

        private bool PayDebt(float now)
        {
            KeepPartyUnhurt();
            if (_coin < 0)
            {
                _coin = 0;
                if (!_isHost) return false;
                Inventory bag = Wizard(Buyer)!.inventory; // the cursed relic may have a hand in gold
                if (bag.ContainsItem(_cursed)) bag.RemoveItem(_cursed, true, false); // without the true the game keeps a cursed one
                Player.goldWallet.balance = PurseThen[0];
                Player.goldDebtWallet.balance = DebtThen[0];
                return false;
            }
            int gold = Player.goldWallet.balance, debt = Player.goldDebtWallet.balance;
            bool right = gold == PurseThen[_coin] && debt == DebtThen[_coin];
            if (_coin == Coins.Length - 1) return right && Steady($"gold {gold} debt {debt}", now);
            _report = $"after coin {_coin}: gold {gold} debt {debt}";
            if (!Held(right, _isHost ? ShownSec : SeenSec, now)) return false;
            _coin++;
            if (_isHost) LootManager.DropGold(Wizard(0)!.transform.position, Coins[_coin]);
            return false;
        }

        // -- The pinata ------------------------------------------------------------------------------

        private static Pinata? ThePinata() => SceneThings.All<Pinata>().FirstOrDefault();

        private void Hit(Pinata pinata, float now)
        {
            Vector2 at = pinata.transform.position;
            Player buyer = Wizard(Buyer)!;
            if (_isHost && Away(buyer.transform.position, at) > StepAside && Due(now)) Place(buyer, at + 1.5f * Vector2.down);
            if (_slot != Buyer || now - _stepStart < 2f) return;
            _goal = at;
            _strikes = true;
            _tap = "Skill0";
        }

        // It gets up through two portals. A guest once showed them half a second early, or not at all.
        private static int _portals;
        private static float _portalAt;

        private static void PortalShown()
        {
            _portals++;
            _portalAt = Time.unscaledTime;
        }

        private bool Taunts(float now)
        {
            KeepPartyUnhurt();
            Pinata? pinata = ThePinata();
            if (pinata == null || pinata.fsm == null) return false;
            string state = pinata.fsm.currentStateName;
            _seen |= state == "Hurt";
            if (!_seen) _portals = 0;
            if (_seen && !_seenToo && state == "Taunt")
            {
                _seenToo = true;
                if (_portals != 2 || Time.unscaledTime - _portalAt > PortalSec) Wrong($"{_portals} portals, not two as it gets up");
            }
            if (!_seen) Hit(pinata, now);
            if (state == "Dead" && !_ownDone) Wrong("it died without the token");
            bool unhurt = pinata.health.CurrentHealthValue >= (int)pinata.health.healthStat.ModifiedValue;
            if (!Held(_seenToo && state != "Hurt" && unhurt && !DialogManager.dialogInProgress && AllWizards(p => !Paused(p)), 2f, now)) return false;
            _report = "health " + pinata.health.CurrentHealthValue;
            return true;
        }

        private bool Bursts(float now)
        {
            KeepPartyUnhurt();
            Pinata? pinata = ThePinata();
            bool dead = pinata == null || pinata.fsm == null || pinata.fsm.currentStateName == "Dead";
            if (!dead) Hit(pinata!, now);
            if (!dead || Wizard(Buyer)!.inventory.ContainsItem(PinataToken)) return false;
            int arcana = SceneThings.All<SkillDrop>().Length;
            // They fall out only when the lights are over, about three seconds after the blow.
            if (!Steady($"{Relics(Wizard(Buyer)!)}, {arcana} to pick up", now) || arcana == 0) return false;
            Covered("Pinata", Buyer, _report);
            return true;
        }

        // -- In front of the last boss -----------------------------------------------------------------

        private static SkillStoreItem[] CardsForSale() => SceneThings.All<SkillStoreItem>()
            .Where(s => !s.usePlatinumCost && !string.IsNullOrEmpty(s.skillID) && s.promptTrigger != null)
            .OrderBy(s => s.transform.position.x).ThenBy(s => s.transform.position.y).ToArray();

        private bool LastHall(float now)
        {
            if (_isHost && Once(now, 2f)) GameController.LoadLevel(LastBossScene);
            if (!Arrived(LastBossScene) || !AllWizards(p => !Paused(p))) return false;
            // The host rolls a card when somebody comes near.
            SkillStoreItem? any = SceneThings.All<SkillStoreItem>().FirstOrDefault();
            if (_isHost && any != null && Due(now) && Away(Wizard(Returner)!.transform.position, any.transform.position) > StepAside)
                Place(Wizard(Returner)!, (Vector2)any.transform.position + 1.5f * Vector2.down);
            if (_isHost && Player.goldWallet.balance != Gold) Player.goldWallet.balance = Gold;
            SkillStoreItem[] cards = CardsForSale();
            return cards.Length == Cards && Player.goldWallet.balance == Gold && Steady(Goods(cards), now);
        }

        // A bought one goes into the fifth place, which LoadoutOf leaves out.
        private static string Arcana(Player p) => string.Join("|", p.assignedSkills.Select(s => s != null ? s.skillID : "").ToArray())
            + "+" + (p.stockSkill != null ? p.stockSkill.skillID : "");

        // Free ones and those the wizard knows are no use: the purchase must show.
        private bool BuyCard(int buyer, float now)
        {
            SkillStoreItem[] cards = CardsForSale();
            Player wizard = Wizard(buyer)!;
            if (_left < 0)
            {
                if (!Held(cards.Length > 0, 1f, now)) return false;
                SkillStoreItem? choice = cards.FirstOrDefault(c => !Arcana(wizard).Contains(c.skillID) && c.Cost <= Player.goldWallet.balance);
                if (choice == null) { Wrong("no card to buy: " + Goods(cards)); return true; }
                _wanted = choice.skillID;
                _left = cards.Length;
            }
            bool has = Arcana(wizard).Contains(_wanted);
            SkillStoreItem? shelf = cards.FirstOrDefault(c => c.skillID == _wanted);
            if (!has && shelf != null) BuyFrom(shelf, buyer, now);
            if (!has || shelf != null) return false;
            string all = string.Join(" ", Enumerable.Range(0, Players).Select(slot => Arcana(Wizard(slot)!)).ToArray());
            if (!Steady($"{all} left {Goods(cards)} gold {Player.goldWallet.balance}", now)) return false;
            if (cards.Length != _left - 1 && !_ownDone) Wrong($"{cards.Length} cards are left of {_left}");
            Covered("SkillStoreItem", buyer, _wanted);
            return true;
        }

        private bool _heldAfterTalk, _menuLetGo;

        // The talk goes over into the game's own hold of every wizard. The others are still told of a menu, or their copy of this
        // wizard gets up until their own screen holds it. Without the fix (InputCapture: MenuStance.IsOpen for Says) this fails.
        private void WatchTheHold()
        {
            var fsm = Wizard(0)?.fsm;
            if (fsm == null || fsm.currentStateName != "Paused" || fsm.defaultStateName != "Paused") return;
            _heldAfterTalk = true;
            if ((InputCapture.SaidOptions & AimOptions.InMenu) == 0) _menuLetGo = true;
        }

        private bool StartOver(float now)
        {
            if (_loads == _loadsBefore && !LoadingScreen.loading)
            {
                if (_isHost) WatchTheHold();
                Npc? looper = Person(typeof(LoopNpc));
                if (looper != null) _price = RunChoiceSync.CostOf(looper);
                Talk(typeof(LoopNpc), 0, now);
                return false;
            }
            if (!ArrivedOnFloor() || !Steady($"loop {GameController.loopCount} tier {GameController.tierCount} stage {GameController.stageCount} {SceneName}", now)) return false;
            if (_ownDone) return true;
            if (_isHost && !_heldAfterTalk) Wrong("the game never held the wizard after the talk, so nothing is shown about its menu");
            if (_menuLetGo) Wrong("the menu was said to be over while the game still held the wizard after the talk");
            if (GameController.loopCount != 1 || GameController.tierCount != 0 || GameController.stageCount != 1) Wrong("the run did not start over");
            int paid = _platinum - Player.platWallet.balance;
            if (_price <= 0 || paid != (_isHost ? _price : 0)) Wrong($"this player paid {paid} platinum, the price is {_price} for the host");
            Covered("LoopNpc", 0, _report);
            return true;
        }
    }
}
#endif
