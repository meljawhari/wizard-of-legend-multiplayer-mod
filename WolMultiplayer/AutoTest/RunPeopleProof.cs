#if DEBUG
using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // The people who change the run for everybody (RunChoiceSync), with 500 platinum in every save.
    //
    //   run-people (3)          all have beaten three bosses, but not the last one: after that the jeweler has gone. In the
    //                           hub the merchant alters the outfits of slots 0 and 2 at once, with the same powers on every
    //                           screen, also after slot 2 has come back, and again when both have changed their clothes, which undoes it. Slot 1 opens the boss rush, the host orders random
    //                           builds, slots 1 and 2 ask the jeweler at the same moment and then
    //                           both the one for harder runs. Slot 1 asks again for what is already there. Slot 2 names the first area and
    //                           loses the connection before it hears the host's yes, and comes back. The first floor has it all: the mode, the difficulty, the area, and
    //                           for every wizard the same new build on every screen. All die, and in the own room nothing
    //                           of it is left. In the hub the host orders the harder run alone. Back in the own room slot 2
    //                           asks the mirror for the tutorial, and all go there and have a wizard there.
    //   run-people-locked (2)   only the guest has unlocked the boss rush: it is told why it cannot have it, keeps its platinum
    //                           and can walk on. The host's crates stand there on its screen too, and the jeweler, though the guest has
    //                           beaten the last boss, where Nox stands instead. Without RunNumbersSync.Cleared (the own save): "steps" stops there. Then the host asks the mirror
    //
    // The host has said yes to slot 2 and done it, and neither the answer nor the bill reaches it (LoseAnswer). Just before, it paid 3 of its own
    // for something that the host never hears of (platinum-over-a-return). Back in the hub the first area is as it asked and it must own the price
    // less, not 3 less or the price and 3. Without the fix: in BuyerPlatinum.OnPeerJoined return at once: 3 less.
    //
    // Every no is seen and heard on every screen, also where the person is not unlocked ("refused" in the reports, and the sign in the recordings).
    // Without RunChoiceSync.ShowRefusal in HostAsked: run-people-locked stops at "refused", run-people at "gold" or "hard-mode" if two asked at once.
    //
    // Every screen reports what is in force in its own game, which must be the same on all. A person is paid once, by one
    // player: each writes down what it has spent, and the host adds it up.
    // One line per person and side for the coverage list: interaction.<class>-<host or guest>.
    [Scenario("run-people", 0)]
    [Scenario("run-people-locked", 1)]
    internal sealed class RunPeopleProof : EndingRun
    {
        private const int HardDifficulty = 3;
        private const int Returner = 2;
        private static readonly int[] Dandies = { 0, Returner }; // whose outfits are altered, both at once
        private static readonly string[] Bosses = { "EarthBoss", "FireBoss", "IceBoss" };

        private sealed class Offer
        {
            public string Step = "";
            public Type Kind = typeof(Npc);
            public RunChoice Choice;
            public int[] Talkers = new int[0];
        }

        private static readonly Offer[] Offers =
        {
            new Offer { Step = "boss-rush", Kind = typeof(BossRushNpc), Choice = RunChoice.BossRush, Talkers = new[] { 1 } },
            new Offer { Step = "random-build", Kind = typeof(RandomBuildNpc), Choice = RunChoice.RandomBuild, Talkers = new[] { 0 } },
            new Offer { Step = "gold", Kind = typeof(JewelerNpc), Choice = RunChoice.Gold, Talkers = new[] { 1, 2 } },
            new Offer { Step = "hard-mode", Kind = typeof(DifficultyNpc), Choice = RunChoice.HardMode, Talkers = new[] { 1, 2 } },
        };

        private static readonly Offer FirstArea = // its yes is the one that the break swallows
            new Offer { Step = "first-area", Kind = typeof(EpicBeardWizardNpc), Choice = RunChoice.IceFirst, Talkers = new[] { Returner } };
        private static readonly Offer HardModeByHost =
            new Offer { Step = "hard-mode-host", Kind = typeof(DifficultyNpc), Choice = RunChoice.HardMode, Talkers = new[] { 0 } };
        private const string NewOutfit = "Patience";
        private const int PaidUnheard = 3;

        private readonly bool _locked;
        private readonly StageFile[] _spent;
        private int _platinum, _priceOfAll, _refusals;
        private bool _paidUnheard;
        private static bool _losesAnswer, _answerLost; // slot 2
        private static int _thanks; // sparkles and emotes that this screen showed since the last purchase came to it
        private string _looksInHub = "", _area = "";

        public RunPeopleProof(IScenarioHost host, int locked) : base(host, "run-people", players: locked == 1 ? 2 : 3, totalLimitSec: 960f)
        {
            _locked = locked == 1;
            _spent = Enumerable.Range(0, Players).Select(slot => new StageFile("run-people-spent-" + slot)).ToArray();
            if (_isHost) foreach (StageFile file in _spent) file.Clear();
            F4Notices.Apply();
            // The sparkle or emote of a purchase. Without the fix: in RunChoiceSync.cs let ShowThanks begin with "return;". Every screen whose player
            // did not talk then fails its step of the purchase.
            foreach (var type in new[] { typeof(EmoteEmitter), typeof(ParticleEffect) })
                foreach (var emit in AccessTools.GetDeclaredMethods(type).Where(m => m.Name == "Emit"))
                    F4Patches.Harmony.Patch(emit, postfix: new HarmonyMethod(typeof(RunPeopleProof), nameof(Thanked)));

            var steps = new List<Step>
            {
                new Step("join", 100f, Join),
                new Step("start", 80f, now => InOwnRoom(_start, now)),
                new Step("hub", 60f, now => TakePortal(HubScene, 1, now) && InHub(now)),
            };
            if (_locked)
            {
                steps.Add(new Step("refused", 60f, Refused));
                steps.Add(new Step("home", 60f, HomeAgain));
                steps.Add(new Step("mirror", 60f, now => Mirror(0, now)));
            }
            else
            {
                steps.Add(new Step("outfit", 60f, now => AlterOutfit(now), needed: false));
                foreach (Offer offer in Offers)
                {
                    Offer it = offer; // for the closures
                    steps.Add(new Step(it.Step, 60f, now => Buy(it, now), needed: false));
                    steps.Add(new Step(it.Step + "-paid", 15f, now => PaidOnce(it, now), needed: false));
                }
                steps.Add(new Step("asked-again", 45f, AskAgain, needed: false));
                steps.Add(new Step("drop-and-return", 105f, DropAndReturn));
                steps.Add(new Step(FirstArea.Step + "-paid", 15f, now => PaidOnce(FirstArea, now), needed: false));
                steps.Add(new Step("new-clothes", 30f, NewClothes, needed: false));
                steps.Add(new Step("first-floor", 75f, FirstFloor));
                steps.Add(new Step("run-over", 90f, RunOver));
                steps.Add(new Step("hub-again", 60f, now => TakePortal(HubScene, 1, now) && InHubAgain(now)));
                steps.Add(new Step(HardModeByHost.Step, 60f, now => Buy(HardModeByHost, now), needed: false));
                steps.Add(new Step(HardModeByHost.Step + "-paid", 15f, now => PaidOnce(HardModeByHost, now), needed: false));
                steps.Add(new Step("home", 60f, HomeAgain));
                steps.Add(new Step("mirror", 60f, now => Mirror(Returner, now)));
            }
            steps.Add(new Step("leave", 25f, Leave));
            Steps = steps.ToArray();
        }

        protected override bool MayBeOffline => base.MayBeOffline || StepName == "drop-and-return";
        protected override bool NewOutfits => true;

        protected override void BeforeRun()
        {
            GameData data = GameDataManager.gameData;
            SaveSandbox.GivePlatinum(data, SaveSandbox.AdvancedPlatinum);
            if (!_locked || !_isHost) foreach (string boss in Bosses) data.gameStats.EnemyDefeated(boss);
            if (_locked && !_isHost) data.gameStats.EnemyDefeated("FinalBoss");
            GameDataManager.Save(false, false);
        }

        protected override void StepBegins()
        {
            _platinum = Player.platWallet != null ? Player.platWallet.balance : 0;
            _refusals = RunChoiceSync.StatRefused;
        }

        private int Spent => _platinum - Player.platWallet.balance;

        private bool InHub(float now)
        {
            if (!Held(Arrived(HubScene) && !DialogManager.dialogInProgress && AllWizards(p => !Paused(p)), 3f, now)) return false;
            int owned = Player.platWallet.balance;
            if (owned == SaveSandbox.AdvancedPlatinum) return true;
            Fail($"this player has {owned} platinum, not {SaveSandbox.AdvancedPlatinum}: nothing could be bought");
            return false;
        }

        private bool InHubAgain(float now)
        {
            if (!Held(Arrived(HubScene) && !DialogManager.dialogInProgress && AllWizards(p => !Paused(p)), 3f, now)) return false;
            Player.platWallet.balance = SaveSandbox.AdvancedPlatinum; // most of it is spent
            return true;
        }

        private bool HomeAgain(float now)
        {
            if (_isHost && !LoadingScreen.loading && Once(now, 2f)) GameController.LoadLevel(RoomScene);
            return Held(Arrived(RoomScene) && AllWizards(p => !Paused(p)), 2f, now);
        }

        private static string State() =>
            $"in force {InForce()} gold {Player.goldWallet.balance} first area {GameController.levelNameList[0]}";

        // -- In the hub ---------------------------------------------------------------------------

        // Everything that changes the wizard's numbers, short enough to be reported.
        private static string Powers()
        {
            string[] lines = WizardLook.Capture(Players).Split('\n');
            return string.Join("; ", Dandies.Select(slot =>
            {
                string start = "P" + slot + ".stats|";
                string all = string.Join("\n", lines.Where(line => line.StartsWith(start)).ToArray());
                return $"P{slot} powers {all.Length}:{all.GetHashCode()}";
            }).ToArray());
        }

        private static bool AllAltered => Dandies.All(slot => OutfitAlteration.On(Wizard(slot)!));

        private bool AlterOutfit(float now)
        {
            if (_powersBefore == "") _powersBefore = Powers();
            Npc? merchant = Person(typeof(OutfitMerchantNpc));
            if (merchant == null) return false;
            int price = RunChoiceSync.CostOf(merchant);
            bool over = true;
            foreach (int slot in Dandies) over &= Talk(typeof(OutfitMerchantNpc), slot, now);
            if (!over || !AllAltered || !Steady(Powers(), now)) return false;
            if (_ownDone) return true;
            if (Spent != (Dandies.Contains(_slot) ? price : 0)) Wrong($"this player paid {Spent}, the price is {price}");
            string[] was = _powersBefore.Split(';'), then = Powers().Split(';');
            for (int i = 0; i < Dandies.Length; i++)
            {
                if (was[i] == then[i]) Wrong($"the wizard of slot {Dandies[i]} is as before");
                else if (_isHost) _host.Pass("interaction.OutfitMerchantNpc-" + (Dandies[i] == 0 ? "host" : "guest"), then[i]);
            }
            OutfitWays.Worn(_host, "Merchant", Dandies);
            return true;
        }

        private string _powersBefore = "";

        private bool Buy(Offer offer, float now)
        {
            bool over = true;
            foreach (int talker in offer.Talkers) over &= Talk(offer.Kind, talker, now);
            // Not yet here, so nothing was said of it: what shows from now on is its thanks.
            if (!RunChoices.Has(InForce(), offer.Choice)) _thanks = 0;
            if (_priceOfAll == 0 && Person(offer.Kind) != null) _priceOfAll = RunChoiceSync.CostOf(Person(offer.Kind)!);
            if (!over || !RunChoices.Has(InForce(), offer.Choice)
                || !Steady($"{State()} refused {RunChoiceSync.StatRefused - _refusals}", now)) return false; // the slower of two, seen by all
            if (!_ownDone)
            {
                bool may = offer.Talkers.Contains(_slot);
                if (Spent != 0 && !(may && Spent == _priceOfAll)) Wrong($"this player paid {Spent}, the price is {_priceOfAll}");
                _spent[_slot].Write($"{offer.Step} {Spent}");
                // The host that talks sees what the game does itself, in an order of its own.
                if (!(_isHost && may))
                {
                    if (_thanks > 0) _host.Pass($"thanks-{offer.Step}", $"{_thanks} sparkles and emotes here");
                    else _host.Fail($"thanks-{offer.Step}", "no sparkle and no emote of this purchase on this screen");
                }
            }
            return true;
        }

        private static void Thanked() => _thanks++;

        private bool PaidOnce(Offer offer, float now)
        {
            if (_ownDone) return true;
            int price = _priceOfAll, sum = 0;
            if (!_isHost)
            {
                if (_spent[_slot].Read().Split(' ')[0] != offer.Step) Wrong("nothing was bought");
                _priceOfAll = 0;
                return true;
            }
            foreach (StageFile file in _spent)
            {
                string[] words = file.Read().Split(' ');
                if (words.Length != 2 || words[0] != offer.Step) return false;
                sum += int.Parse(words[1]);
            }
            string check = $"interaction.{offer.Kind.Name}-{(offer.Talkers.Contains(0) ? "host" : "guest")}";
            string detail = $"all together paid {sum}, the price is {price}";
            if (price > 0 && sum == price) _host.Pass(check, detail);
            else _host.Fail(check, detail);
            _priceOfAll = 0;
            return true;
        }

        private bool AskAgain(float now)
        {
            string before = State();
            if (!Talk(typeof(BossRushNpc), 1, now) || !Steady(before, now)) return false;
            if (!_ownDone && Spent != 0) Wrong($"paid {Spent} for what is already there");
            return true;
        }

        private bool DropAndReturn(float now)
        {
            if (_priceOfAll == 0 && Person(FirstArea.Kind) != null) _priceOfAll = RunChoiceSync.CostOf(Person(FirstArea.Kind)!);
            if (_slot == Returner && !_answerLost)
            {
                if (!_paidUnheard)
                {
                    _paidUnheard = true;
                    Player.platWallet.Withdraw(PaidUnheard);
                    BuyerPlatinum.PaidAhead(PaidUnheard);
                    LoseAnswer();
                }
                Talk(FirstArea.Kind, Returner, now);
                return false;
            }
            if (_isHost && !RunChoices.Has(InForce(), FirstArea.Choice)) Talk(FirstArea.Kind, Returner, now); // puts the wizard there
            if (!DropAndReconnect(now, Returner) || !Ready || SceneName != HubScene) return false;
            _area = GameController.levelNameList[0];
            _looksInHub = Looks();
            if (!Steady(State() + " " + Powers(), now)) return false;
            if (_ownDone) return true;
            if (!AllAltered) Wrong("an outfit is no longer altered");
            if (!RunChoices.Has(InForce(), FirstArea.Choice)) Wrong("the first area is not what slot 2 asked for");
            _spent[_slot].Write($"{FirstArea.Step} {Spent}");
            if (_slot == Returner)
            {
                string paid = $"{Spent} platinum less, the price is {_priceOfAll}";
                if (Spent == _priceOfAll && _priceOfAll > 0) _host.Pass("platinum-over-a-return", paid);
                else _host.Fail("platinum-over-a-return", paid);
            }
            OutfitWays.Worn(_host, "Return", Dandies);
            return true;
        }

        // Slot 2: from its yes on nothing of what the host says about it arrives, and then the line is cut (DropAndReconnect).
        private static void LoseAnswer()
        {
            _losesAnswer = true;
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(RunChoiceSync), "GuestReceive"), prefix: new HarmonyMethod(typeof(RunPeopleProof), nameof(IsHeard)));
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(BuyerPlatinum), "Told"), prefix: new HarmonyMethod(typeof(RunPeopleProof), nameof(BillIsHeard)));
        }

        private static bool IsHeard(RunChoiceNews __0)
        {
            if (!_losesAnswer || __0.Answer != RunAnswer.Done || __0.Slot != Returner) return true;
            _losesAnswer = false;
            _answerLost = true;
            return false;
        }

        private static bool BillIsHeard(byte[] __1) => !_losesAnswer || !PurchaseWire.IsBill(__1);

        // As the wardrobe does it, on the screen of the one who wears them.
        private bool NewClothes(float now)
        {
            if (Once(now, 1f))
            {
                _powersBefore = Powers();
                if (Dandies.Contains(_slot) && !Wizard(_slot)!.EquipOutfit(NewOutfit)) Wrong($"outfit {NewOutfit} was refused");
            }
            if (!_acted || !Dandies.All(slot => Wizard(slot)!.outfitID == NewOutfit) || !Steady(Powers() + " " + Looks(), now)) return false;
            if (_ownDone) return true;
            if (Dandies.Any(slot => OutfitAlteration.On(Wizard(slot)!))) Wrong("the new clothes count as altered");
            string[] was = _powersBefore.Split(';'), then = Powers().Split(';');
            for (int i = 0; i < Dandies.Length; i++)
                if (was[i] == then[i]) Wrong($"the wizard of slot {Dandies[i]} still has the altered powers");
            _looksInHub = Looks();
            return true;
        }

        private bool Refused(float now)
        {
            if (_isHost && Person(typeof(BossRushNpc)) != null) Wrong("the host has unlocked it, so nothing can be refused");
            bool over = Talk(typeof(BossRushNpc), 1, now);
            bool told = _slot != 1 || F4Notices.ContainsSub("The host has not unlocked this");
            // The host has them, and they stop the guest's wizard there.
            if (!Held(over && told && RunNumbersSync.CratesStand == true && RunNumbersSync.NoxIsThere == false && AllWizards(p => !Paused(p)), 2f, now)) return false;
            if (!_ownDone && Spent != 0) Wrong($"paid {Spent} for nothing");
            if (!_ownDone && RunChoiceSync.StatRefused - _refusals != 1) Wrong($"this screen showed {RunChoiceSync.StatRefused - _refusals} refusals, not 1");
            _report = State();
            if (!_ownDone && InForce() != 0) Wrong("it is in force all the same");
            return true;
        }

        // -- The run ------------------------------------------------------------------------------

        private bool FirstFloor(float now)
        {
            TakePortal(string.Empty, 1, now);
            if (!ArrivedOnFloor()) return false;
            string relics = string.Join(" ", Enumerable.Range(0, Players).Select(slot => Relics(Wizard(slot)!)).ToArray());
            if (!Steady($"{SceneName} rush {Level.isBossRushMode} difficulty {GameController.startingDifficulty} gold {Player.goldWallet.balance} {Looks()} {relics}", now))
                return false;
            if (_ownDone) return true;
            if (SceneName != _area) Wrong("the first area was to be " + _area);
            if (!Level.isBossRushMode) Wrong("no boss rush");
            if (GameController.startingDifficulty != HardDifficulty) Wrong("not harder");
            int stagger = UnityEngine.Mathf.RoundToInt(Boss.BaseHurtDurationMultiplier.CurrentValue * 100f);
            if (stagger != 100 - 2 * HardDifficulty) Wrong($"a boss staggers for {stagger} percent of the usual time");
            if (Looks() == _looksInHub) Wrong("no new builds");
            for (int slot = 0; slot < Players; slot++)
                if (Wizard(slot)!.inventory.itemDict.Count != 1) Wrong($"slot {slot} has {Wizard(slot)!.inventory.itemDict.Count} relics, a build has one");
            OutfitWays.Worn(_host, "RandomBuild", 0, 1, Returner);
            return true;
        }

        private bool RunOver(float now)
        {
            if (_loads == _loadsBefore && !LoadingScreen.loading)
            {
                if (_isHost && Once(now, 2f))
                    for (int slot = 0; slot < Players; slot++) Fell(slot);
                if (_isHost && Spectate.RunOver && now - _stepStart > 8f) _tap = "Confirm";
                return false;
            }
            if (ArrivedWithoutWizards(RoomScene) && !_start.PumpRejoin(now)) { End(); return false; }
            if (!Arrived(RoomScene) || !AllWizards(p => !p.IsDead)) return false;
            string left = $"in force {InForce()} rush {Level.isBossRushMode} difficulty {GameController.startingDifficulty}";
            if (!Steady(left, now)) return false;
            if (!_ownDone && left != "in force 0 rush False difficulty 0") Wrong("something is left of the last run");
            return true;
        }

        private bool Mirror(int talker, float now)
        {
            if (_loads == _loadsBefore && !LoadingScreen.loading)
            {
                Talk(typeof(MirrorNpc), talker, now);
                return false;
            }
            // There everybody is dressed anew, in the robe of the beginning.
            HostJoinsAgain(_start, now);
            if (!Held(!_stopped && Ready && SceneName == "Tutorial" && (_isHost || NetManager.IsConnected), 3f, now)) return false;
            if (_ownDone) return true;
            OutfitWays.Worn(_host, "Mirror", 0, 1);
            if (_isHost) _host.Pass("interaction.MirrorNpc-" + (talker == 0 ? "host" : "guest"), "everybody is in the tutorial");
            return true;
        }
    }
}
#endif
