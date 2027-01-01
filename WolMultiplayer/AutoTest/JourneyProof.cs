#if DEBUG
using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;
using Object = UnityEngine.Object;

namespace WolMultiplayer.AutoTest
{
    // journey: one evening of three friends, in one session and without a shortcut between scenes.
    //
    //   join, tutorial, hub, own room, new loadout, everybody in the menu, a changed setting, the
    //   run portal, a purchase, a bank loan and another spare arcana, two floors, somebody dies and
    //   watches, somebody drops and returns, boss, duel, the run ends, back to the title, versus, rematch, goodbye
    //
    // The steps are listed in the constructor. The host opens a step for everybody once all three
    // are done with the one before (StageFile, so it works while a player is away). Every instance
    // checks its own screen; a check carries the name of its step. A step that takes too long, or
    // fails, ends the run and is the last one in the log. What the instances report about a step
    // (loadouts, gold, winner) must be equal on all of them.
    //
    // Every scene change is one the game offers: title menu, dialogue, portal, summary, arena door.
    // Helped along, always by the host, whose word counts on every screen: wizards are put near the
    // thing to walk to, do not get hurt on the floors, and enemies, the boss and the losers of a
    // duel or round fall on command. Gold is set to the same amount everywhere. The boss skips its
    // speech, and the first floor is locked to Ice as the level-lock wizard in the hub does it.
    //
    // Needs 3 instances and a host with a fresh save.
    [Scenario("journey")]
    internal sealed class JourneyProof : StepRun
    {
        private const string MuseumScene = "Tutorial", WakeUpScene = "PlayerRoomTutorial";
        private const string LastWakeUpDialogue = "PlayerRoomTutorial-Intro1";
        private const string FirstFloor = "Ice";
        private const string NewOutfit = "Patience", NewBasic = "AirSpinBasic", NewSpare = "UseFrostFan";
        private const string Token = "TokenShuffler"; // the card shuffler takes it, on the own screen
        private const byte RejoinTimeSetting = 8;
        private const int Gold = 1000;

        // Who does what.
        private const int Friend = 1;    // talks, calls the guardians, buys, drops out, wins
        private const int Unlucky = 2;   // dies on the second floor

        private const float CameraSlack = 2.5f;    // units

        private readonly F4HostBootstrapper _start;
        private readonly F4HostBootstrapper _startVersus;

        private int _rejoinTimeBefore;
        private bool _rejoinTimeKnown;

        // Current step.
        private string _purseBefore = "";
        private readonly HashSet<int> _watched = new HashSet<int>();

        public JourneyProof(IScenarioHost host) : base(host, "journey", players: 3, totalLimitSec: 600f)
        {
            _start = new F4HostBootstrapper(host, "start", menuIndex: 1);
            _startVersus = new F4HostBootstrapper(host, "versus-lobby", menuIndex: 2);
            Steps = new[]
            {
                new Step("join", 100f, Join),
                new Step("start", 80f, StartGame),
                new Step("tutorial-arcana", 90f, TalkForArcana),
                new Step("tutorial-wake-up", 60f, WakeUp),
                new Step("tutorial-exit", 45f, now => TakePortal(HubScene, 0, now) && Arrived(HubScene)),
                new Step("hub", 50f, Hub),
                new Step("own-room", 45f, now => TakePortal(RoomScene, Friend, now) && Arrived(RoomScene)),
                new Step("change-loadout", 25f, ChangeLoadout),
                new Step("pause-together", 25f, PauseTogether),
                new Step("change-setting", 20f, ChangeSetting),
                new Step("back-to-hub", 45f, now => TakePortal(HubScene, Unlucky, now) && Arrived(HubScene)),
                new Step("run-start", 50f, StartRun),
                new Step("buy", 30f, Buy),
                new Step("loan-and-spare", 30f, LoanAndSpare),
                new Step("floor-1-guardian", 50f, CallGuardian),
                new Step("floor-1-exit", 50f, now => LeaveFloor(now, Friend) && ArrivedOnFloor()),
                new Step("die-and-spectate", 40f, DieAndSpectate),
                new Step("drop-and-return", 75f, DropAndReturn),
                new Step("floor-2-guardian", 50f, CallGuardian),
                new Step("floor-2-exit", 50f, now => LeaveFloor(now, Friend) && ArrivedAtBoss()),
                new Step("boss", 60f, Boss),
                new Step("boss-duel", 40f, Duel),
                new Step("boss-exit", 50f, now => LeaveFloor(now, Friend) && ArrivedOnFloor()),
                new Step("run-over", 30f, RunOver),
                new Step("back-to-title", 40f, BackToTitle),
                new Step("versus-lobby", 60f, VersusLobby),
                new Step("versus-door", 45f, now => TakePortal(ArenaScene, Unlucky, now) && Arrived(ArenaScene)),
                new Step("versus-match", 110f, Match),
                new Step("versus-rematch", 60f, Rematch),
                new Step("saves", 20f, now => { HostJoinsAgain(_startVersus, now); return CheckSaves(now); }),
                new Step("leave", 25f, now => { if (_isHost) HostJoinsAgain(_startVersus, now); return Leave(now); }),
            };
        }

        protected override bool TalksItself => StepName == "tutorial-arcana";
        protected override bool MayBeOffline => base.MayBeOffline || StepName == "drop-and-return";

        protected override void StepBegins()
        {
            _watched.Clear();
        }

        protected override void CleanUp()
        {
            if (_isHost && _rejoinTimeKnown) Settings.Set(RejoinTimeSetting, _rejoinTimeBefore);
        }

        // -- Join and tutorial ------------------------------------------------------------------------

        private bool StartGame(float now)
        {
            if (_start.Pump(now) == F4HostBootstrapper.Status.Failed) { End(); return false; }
            // The pause lets the slower screens finish loading before anybody talks.
            return Held(SceneName == MuseumScene && Ready, 6f, now);
        }

        // One player talks to the two workers who hand out arcana and to the last one.
        private bool TalkForArcana(float now)
        {
            if (SceneName == WakeUpScene)
            {
                if (!_seen) Fail("the museum was left without the four arcana on every wizard");
                else if (TutorialSync.CutscenesPlayed != 1) Fail($"the cutscene ran {TutorialSync.CutscenesPlayed} times");
                else return !LoadingScreen.loading; // the host's wizard joins again in the next step
                return false;
            }
            if (!_seen && Ready && AllWizards(p => ScenarioGates.LoadoutOf(p) == ScenarioGates.DefaultLoadout))
            {
                _seen = true;
                _seenAt = now;
            }
            if (TutorialSync.CutscenesPlayed > 0 || LoadingScreen.loading) return false;

            Player? talker = Wizard(Friend);
            if (talker == null || !(_isHost || _slot == Friend)) return false;
            string id = !talker.HasSkill("ShootFireArc") ? "MuseumWorker-Arcana"
                : !talker.HasSkill("ShootFireball") ? "MuseumWorker-Signature"
                : "MuseumFinalEventNpc";
            // Let every screen see the arcana before the scene changes.
            if (id == "MuseumFinalEventNpc" && (!_seen || now - _seenAt < 3f)) return false;
            if (_slot == Friend && DialogManager.dialogInProgress) { _tap = "Confirm"; return false; }

            Npc? npc = SceneThings.All<MuseumNpc>().FirstOrDefault(n => n.myDialogID == id);
            if (npc == null) return false;
            Vector2 spot = npc.activationTrigger != null
                ? (Vector2)npc.activationTrigger.bounds.center
                : (Vector2)npc.transform.position;
            // Both the host and the talker move the wizard: it is predicted on its own screen.
            if (((Vector2)talker.transform.position - spot).magnitude > 1.5f) { if (Due(now)) Place(talker, spot); }
            else if (_slot == Friend) _tap = "Interact";
            return false;
        }

        // Each player reads two dialogues on their own screen, then can move.
        private PlayerRoomTutorial? _wakeUpRoom;
        private float _nextRoomLook;

        private bool WakeUp(float now)
        {
            if (!_start.PumpRejoin(now)) { End(); return false; }
            if (DialogManager.dialogInProgress) _seen = true;
            if (_wakeUpRoom == null && now >= _nextRoomLook) { _nextRoomLook = now + 0.5f; _wakeUpRoom = SceneThings.One<PlayerRoomTutorial>(); } // it cannot be noted, so each look is a search
            var room = _wakeUpRoom;
            Player? own = Wizard(_slot);
            bool awake = _seen && Ready && !DialogManager.dialogInProgress && own != null && !Paused(own)
                && room != null && room.landingNpc != null && room.landingNpc.myDialogID == LastWakeUpDialogue;
            return Held(awake, 2f, now);
        }

        // -- Hub and own room ---------------------------------------------------------------------------

        private bool Hub(float now)
        {
            // The first visit greets each player on their own screen.
            if (!Held(SceneName == HubScene && Ready && !DialogManager.dialogInProgress && AllWizards(p => !Paused(p)), 5f, now))
                return false;
            if (_ownDone) return true;
            GameDataManager.Save(true, true);
            _saveInHub = Fields(SaveSandbox.ReloadFromDisk());
            if (_saveInHub["tutorialCleared"] != "1") { Fail("this save would start with the tutorial again"); return false; }
            _report = Looks();
            return true;
        }

        // The guests change, the host keeps what it has. Everybody must see all of it.
        private bool ChangeLoadout(float now)
        {
            if (!_isHost && Once(now, 1f))
            {
                Player me = Wizard(_slot)!;
                if (_slot == Friend && !me.EquipOutfit(NewOutfit)) { Fail($"outfit {NewOutfit} was refused"); return false; }
                me.AssignSkillSlot(0, NewBasic, false, false);
            }
            bool shown = Ready
                && Wizard(Friend)!.outfitID == NewOutfit && BasicOf(Wizard(Friend)!) == NewBasic
                && Wizard(Unlucky)!.outfitID != NewOutfit && BasicOf(Wizard(Unlucky)!) == NewBasic
                && Wizard(0)!.outfitID != NewOutfit && BasicOf(Wizard(0)!) != NewBasic;
            if (!Held(shown, 1f, now)) return false;
            if (_ownDone) return true;
            GameDataManager.Save(true, true);
            _ownSaveEntry = Fields(SaveSandbox.ReloadFromDisk())["p0"];
            string wanted = $"{Wizard(_slot)!.outfitID}|{BasicOf(Wizard(_slot)!)},";
            if (!_ownSaveEntry.StartsWith(wanted)) { Fail($"saved {_ownSaveEntry}, expected {wanted}..."); return false; }
            _report = Looks();
            return true;
        }

        // The world stops once all menus are open and runs as soon as one is closed.
        private bool PauseTogether(float now)
        {
            bool stopped = PauseSync.WorldPaused && Time.timeScale == 0f;
            bool own = PauseSync.IsMenuOpen(_slot);
            if (Once(now, 1f)) GameUI.TogglePause();
            if (!_seen)
            {
                if (!Held(stopped, _slot == Friend ? 4f : 2f, now)) return false; // nobody misses it
                _seen = true;
                if (_slot == Friend) GameUI.TogglePause();
                return false;
            }
            if (!_seenToo)
            {
                if (PauseSync.WorldPaused || Time.timeScale == 0f) return false;
                _seenToo = true;
                _seenAt = now;
            }
            if (own && now - _seenAt > 1f && Due(now)) GameUI.TogglePause();
            bool anyOpen = Enumerable.Range(0, Players).Any(PauseSync.IsMenuOpen);
            return !anyOpen && Time.timeScale == 1f;
        }

        // The host changes the rejoin time in the settings screen; the guests are told.
        private bool ChangeSetting(float now)
        {
            if (!_rejoinTimeKnown)
            {
                _rejoinTimeKnown = true;
                _rejoinTimeBefore = Settings.Effective(RejoinTimeSetting);
            }
            if (_isHost && Once(now, 2f))
            {
                GameUI.TogglePause();
                SettingsMenu.Open(GameController.gameUI.transform, () => { });
                for (int i = 0; i < SettingsMenu.RowCount && SettingsMenu.FocusedId != RejoinTimeSetting; i++) SettingsMenu.MoveFocus(1);
                SettingsMenu.Step(1);
                _seenAt = now;
            }
            if (_isHost && _acted && !_seen && now - _seenAt > 2f)
            {
                _seen = true;
                SettingsMenu.Close();
                GameUI.TogglePause();
            }
            if (Settings.Effective(RejoinTimeSetting) == _rejoinTimeBefore || (_isHost && !_seen)) return false;
            _report = "rejoin time " + Settings.Effective(RejoinTimeSetting);
            return !PauseSync.IsMenuOpen(0);
        }

        // -- The run ----------------------------------------------------------------------------------------

        private bool StartRun(float now)
        {
            if (_isHost && Once(now, 0f)) GameController.NextLevelName = FirstFloor;
            TakePortal(string.Empty, Friend, now);
            if (!NewScene || SceneName != FirstFloor) return false;
            _report = $"tier {GameController.tierCount} stage {GameController.stageCount}";
            return true;
        }

        private bool Buy(float now)
        {
            KeepPartyUnhurt();
            if (Once(now, 1f)) Player.goldWallet.balance = Gold;
            if (!_acted) return false;
            Player buyer = Wizard(Friend)!;
            if (Player.goldWallet.balance < Gold)
            {
                // Everybody pays from the same purse and sees the relic on the buyer.
                _report = Purse();
                return Held(buyer.inventory.itemDict.Count > 1, 1.5f, now);
            }
            if (!(_isHost || _slot == Friend) || !Ready) return false;
            ItemStoreItem? shelf = RelicForSale(Friend, Gold);
            if (shelf == null) { _report = "no relic for sale on this floor"; return false; }
            BuyFrom(shelf, Friend, now);
            if (!_seen)
            {
                _seen = true;
                _host.Note("shelf", $"{shelf.ID} for {shelf.Cost} at {(Vector2)shelf.promptTrigger.bounds.center}, trigger {shelf.promptTrigger.bounds.size}");
            }
            return false;
        }

        // The loan makes debts on every further floor. The token goes on its owner's screen, and so does
        // the choice of a spare arcana.
        private bool LoanAndSpare(float now)
        {
            KeepPartyUnhurt();
            Player friend = Wizard(Friend)!;
            if (_isHost && Once(now, 1f))
                foreach (string relic in new[] { BankLoan.staticID, Token }) friend.inventory.AddItem(relic, false, true);
            if (!_seen && friend.inventory.ContainsItem(Token))
            {
                _seen = true;
                _seenAt = now;
            }
            if (_slot == Friend && _seen && !_seenToo && now - _seenAt > 1f)
            {
                _seenToo = true;
                friend.inventory.RemoveItem(Token, false, false);
                friend.stockSkill = friend.skillsDict[NewSpare];
            }
            bool done = _seen && friend.inventory.ContainsItem(BankLoan.staticID) && !friend.inventory.ContainsItem(Token)
                && friend.stockSkill != null && friend.stockSkill.skillID == NewSpare;
            _report = $"relics {Relics(friend)}, spare {friend.stockSkill?.skillID}";
            return Held(done, 1.5f, now);
        }

        private bool CallGuardian(float now) => Guardian(now, Friend, 3f, bots: false);

        // The dead player's camera follows a friend, and Interact changes to the next one.
        private bool DieAndSpectate(float now)
        {
            KeepPartyUnhurt();
            if (_isHost && Once(now, 3f)) Fell(Unlucky);
            Player? watched = Dead(Unlucky) ? Spectate.WatchedBy(Unlucky) : null;
            if (watched == null) return false;
            if (_watched.Add(watched.playerID)) _seenAt = now;
            if (_slot == Unlucky && now - _seenAt > 1.5f && !_seenToo)
            {
                float off = Vector2.Distance(Camera.main.transform.position, watched.transform.position);
                if (off > CameraSlack) { Fail($"the camera is {off:F1} units away from slot {watched.playerID}"); return false; }
                _seenToo = _watched.Count == Players - 1;
                if (!_seenToo) _tap = "Interact";
            }
            return _watched.Count == Players - 1 && (_slot != Unlucky || _seenToo);
        }

        // A guest's connection dies without a word. The game notices, goes to the title screen and
        // the guest gets back to the same wizard on the same floor.
        private bool DropAndReturn(float now)
        {
            KeepPartyUnhurt();
            if (_slot == Friend && !_acted) _purseBefore = Purse();
            if (!DropAndReconnect(now, Friend)) return false;
            bool asBefore = OnFloor && Ready && !Dead(0) && !Dead(Friend) && Dead(Unlucky)
                && Wizard(Friend)!.outfitID == NewOutfit && BasicOf(Wizard(Friend)!) == NewBasic;
            if (!Held(asBefore, 3f, now)) return false;
            if (_slot == Friend && !_ownDone)
            {
                // Does not end the run: the way on does not depend on it.
                bool same = Purse() == _purseBefore && Player.goldDebtWallet.balance > 0;
                if (same) _host.Pass("return-keeps-gold-and-relics", Purse());
                else _host.Fail("return-keeps-gold-and-relics", $"{Purse()}, before the drop {_purseBefore}");
            }
            _report = $"{SceneName}, {Looks()}";
            return true;
        }

        private static string Purse() => $"gold {Player.goldWallet.balance}, debt {Player.goldDebtWallet.balance}, "
            + $"spare {Wizard(Friend)!.stockSkill?.skillID}, relics {Relics(Wizard(Friend)!)}";

        // Everybody walks into the room. The step ends when the duel that follows the boss is on.
        private bool Boss(float now)
        {
            if (BossDuel.Current >= BossDuel.Phase.Fight)
                return BossDuel.Current == BossDuel.Phase.Fight && !BossDuel.CountingDown && GameController.pvp && _seen;
            KeepPartyUnhurt();
            var room = SceneThings.One<BossRoomEventHandler>();
            if (room == null || !Ready) return false;
            Boss? boss = FightingBoss(room);
            if (boss == null)
            {
                WalkIntoBossRoom(room);
                return false;
            }
            if (!_seen)
            {
                _seen = true;
                _seenAt = now;
            }
            if (_isHost && now - _seenAt > 6f && !_acted)
            {
                _acted = true;
                boss.fsm.ChangeState("Dead", false);
            }
            return false;
        }

        private bool Duel(float now)
        {
            if (_isHost && Once(now, 2f))
            {
                Fell(0);
                Fell(Unlucky);
            }
            if (BossDuel.Current != BossDuel.Phase.Exit || GameController.pvp || !AllWizards(p => !p.IsDead)) return false;
            _report = "winner " + BossDuel.Winner;
            if (BossDuel.Winner != Friend) Fail($"expected winner {Friend}");
            return SceneThings.One<ExitPortal>() != null;
        }

        private bool RunOver(float now)
        {
            if (_isHost && Once(now, 3f))
                for (int slot = 0; slot < Players; slot++) Fell(slot);
            return Spectate.RunOver && AllWizards(p => p.IsDead);
        }

        // From the summary of the run. The guests come along and stay connected.
        private bool BackToTitle(float now)
        {
            if (_isHost && SceneName != TitleScene && !LoadingScreen.loading && now - _stepStart > 2f) _tap = "Cancel";
            bool together = _isHost ? NetManager.PeerSlotCount == Players - 1 : NetManager.IsConnected;
            return Held(SceneName == TitleScene && !LoadingScreen.loading && together, 2f, now);
        }

        // -- Versus -----------------------------------------------------------------------------------------

        private bool VersusLobby(float now)
        {
            if (_startVersus.Pump(now) == F4HostBootstrapper.Status.Failed) { End(); return false; }
            if (!Held(SceneName == LobbyScene && Ready, 2f, now)) return false;
            _report = Looks();
            return true;
        }

        // Host: one round after the other, each won by the same guest.
        private void Referee(float now)
        {
            if (!_isHost) return;
            if (!Arena.RoundRunning) _seenAt = -1f;
            else if (_seenAt < 0f)
            {
                if (Arena.RoundFresh(Enumerable.Range(0, Players))) _seenAt = now;
            }
            else if (now - _seenAt > 2f && Due(now))
            {
                Player? loser = Wizard(Dead(Unlucky) ? 0 : Unlucky);
                if (loser != null && !loser.IsDead) loser.health.TakeDamage(Lethal());
            }
        }

        private bool Match(float now)
        {
            if (PvpMatchEnd.PromptActive())
            {
                int[] wins = Arena.Wins();
                _report = "score " + Score;
                if (wins.Length <= Friend || wins[Friend] < 2 || wins.Sum() != wins[Friend]) { Fail("a wrong score"); return false; }
                return true;
            }
            HostJoinsAgain(_startVersus, now);
            if (!_ownDone) Referee(now);
            return false;
        }

        // The winner wants another one. It starts from zero, and its first round is played.
        private bool Rematch(float now)
        {
            if (PvpMatchEnd.PromptActive())
            {
                ScriptedKeyboard.Active = _slot == Friend;
                if (ScriptedKeyboard.Active && now - _stepStart > 1f) _tap = "Confirm";
                return false;
            }
            int[] wins = Arena.Wins();
            if (!_seen) _seen = wins.Length == Players && wins.Sum() == 0;
            HostJoinsAgain(_startVersus, now);
            if (!_ownDone) Referee(now);
            if (_stopped || !_seen || wins.Sum() == 0) return false;
            _report = "score " + Score;
            if (wins[Friend] != 1 || wins.Sum() != 1) Fail("a wrong score");
            return true;
        }
    }
}
#endif
