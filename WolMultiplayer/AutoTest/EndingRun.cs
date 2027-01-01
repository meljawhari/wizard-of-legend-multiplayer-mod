#if DEBUG
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;
using WolMultiplayer.Network;
using Object = UnityEngine.Object;

namespace WolMultiplayer.AutoTest
{
    // Steps for the end of a won run, for playthrough and for the short scenarios in AfterWinProof.cs.
    internal abstract class EndingRun : StepRun
    {
        protected const string LastBossScene = "FinalBossLevel";
        protected const string EndingScene = EndingSync.EndingScene, CreditsScene = EndingSync.CreditsScene, EpilogueScene = EndingSync.EpilogueScene;
        protected const string NewBasic = "AirSpinBasic";
        protected const float StepAside = 3f;
        private const float OnThisFloorSec = 8f; // without the room, the host goes to the next

        protected readonly F4HostBootstrapper _start;
        protected int _slowReader = -1;   // slot: does not read the talk in the ending, -1 = all read
        protected int _altarTaker = 1, _museumGuide = 1; // slots: who walks to the altar, and out of the museum
        protected int _arcanaBefore;
        protected int _unlocksBefore = -1; // arcana and signatures on arrival in the ending

        protected EndingRun(IScenarioHost host, string files, int players, float totalLimitSec, bool byHand = false) : base(host, files, players, totalLimitSec, byHand)
        {
            _start = Bootstrap("start", menuIndex: 1);
            var talk = typeof(EndingRoomEventHandler).GetNestedTypes(AccessTools.all).Only(t => t.Name.Contains("<SpawnBosses>"), "SpawnBosses of the ending room");
            F4Patches.Harmony.Patch(AccessTools.Method(talk, "MoveNext"), prefix: new HarmonyMethod(typeof(EndingRun), nameof(TalkRuns)));
        }

        // How often the bosses began to talk. The factory of a coroutine may be inlined, so its steps are watched.
        protected static readonly HashSet<object> _talks = new HashSet<object>();

        private static void TalkRuns(object __instance) => _talks.Add(__instance);

        protected override bool TalksItself => _slot == _slowReader && (StepName == "ending" || StepName == "altar");

        protected bool InOwnRoom(F4HostBootstrapper start, float now)
        {
            if (start.Pump(now) == F4HostBootstrapper.Status.Failed) { End(); return false; }
            if (!Held(SceneName == RoomScene && Ready, 2f, now)) return false;
            _report = Looks();
            return true;
        }

        // The host leaves for another floor once.
        protected bool NextFloor(float now)
        {
            if (_isHost && !LoadingScreen.loading && Once(now, 2f)) GameController.LoadLevel(SceneName == "Ice" ? "Earth" : "Ice");
            return ArrivedOnFloor();
        }

        // Again and again, until there is one with the room. The host's screen leaves first, so the others only wait.
        protected bool FloorWith(bool here, float now)
        {
            if (!NextFloor(now)) return false;
            KeepPartyUnhurt();
            if (here) return true;
            if (_isHost && Held(true, OnThisFloorSec, now))
            {
                _loadsBefore = _loads;
                Held(false, 0f, now);
                _acted = false;
            }
            return false;
        }

        protected bool SameFloor(string goods, float now) => Steady($"{SceneName} start {Level.startPosition} {goods}", now);

        // The epilogue shows the first arcana of the game on the wizards. This shows that it does not keep them.
        protected bool ChangeArcana(float now)
        {
            if (!_isHost && Once(now, 1f)) Wizard(_slot)!.AssignSkillSlot(0, NewBasic, false, false);
            if (!Held(Ready && AllWizards(p => BasicOf(p) == NewBasic == (p.playerID != 0)), 1f, now))
                return false;
            if (_ownDone) return true;
            GameDataManager.Save(true, true);
            _saveInHub = Fields(SaveSandbox.ReloadFromDisk());
            _ownSaveEntry = _saveInHub["p0"];
            string wanted = $"{Wizard(_slot)!.outfitID}|{BasicOf(Wizard(_slot)!)},";
            if (!_ownSaveEntry.StartsWith(wanted)) Wrong($"saved {_ownSaveEntry}, expected {wanted}...");
            _report = Looks();
            return true;
        }

        // -- After the win ------------------------------------------------------------------------

        protected static int ArcanaInSave() => int.Parse(Fields(SaveSandbox.ReloadFromDisk())["skills"].Split(':')[1]);

        protected static int UnlocksInSave()
        {
            var save = Fields(SaveSandbox.ReloadFromDisk());
            return int.Parse(save["skills"].Split(':')[1]) + int.Parse(save["signatures"].Split(':')[1]);
        }

        // The summary of the run is on the screen as far as its "Confirm", the last thing it shows. Only then is it
        // decided whether it tells of a win: the object that holds its buttons is there all the time.
        protected static bool SummaryStands() =>
            Traverse.Create(GameUI.deathSummary).Field("stats").GetValue<Dictionary<string, Text>>()["confirm"].transform.parent.gameObject.activeInHierarchy;

        // The time of the run and, after a boss rush, of each boss, as the summary shows them.
        protected static string TimesInSummary()
        {
            var lines = Traverse.Create(GameUI.deathSummary).Field("stats").GetValue<Dictionary<string, Text>>();
            string bosses = Level.isBossRushMode ? lines["breakValue"].text : "";
            return $"time {lines["time"].text} {bosses.Replace("\r", "").Replace('\n', ' ')}";
        }

        // The list of best runs, which is each player's own; in a sandbox this run is the only one in it.
        protected static string BestRunTimes() =>
            "best runs " + string.Join("/", GameDataManager.gameVars.GetRunEntries().Select(run => run == null ? "" : run.timeText).ToArray());

        protected void CheckSummary()
        {
            if (!Traverse.Create(GameUI.deathSummary).Field("gameWon").GetValue<bool>()) Wrong("the summary says that the run was lost");
            if (GameController.totalTime <= 0f) Wrong("the summary shows no time for the run");
        }

        protected static string NameWinner(PlayerRunData? winner) => "winner " + (winner != null ? winner.playerID.ToString() : "unknown");

        // Somebody walks up to the throne; the bosses appear and talk, on every screen for itself.
        protected bool Ending(float now)
        {
            var room = SceneThings.All<EndingRoomEventHandler>().FirstOrDefault();
            if (room == null || !Ready) return false;
            var trigger = room.GetComponent<BoxCollider2D>();
            if (trigger.enabled)
            {
                _talks.Clear();
                Vector2 to = trigger.bounds.center;
                Vector2 from = Wizard(0)!.transform.position;
                if (_isHost && Once(now, 2f) && (from - to).magnitude > trigger.bounds.extents.magnitude + StepAside)
                    Place(Wizard(0)!, to + (from - to).normalized * (trigger.bounds.extents.magnitude + 1f));
                if (_isHost && _acted) _goal = to;
                return false;
            }
            if (_talks.Count > 1) Wrong("the bosses began to talk more than once");
            if (GameUI.dialogManager.IsActive)
            {
                _seen = true;
                if (_slot != _slowReader) _tap = "Confirm";
            }
            _report = NameWinner(RunData.GetWinnerData());
            if (_slot == _slowReader) return Held(GameUI.dialogManager.IsActive && Paused(Wizard(_slot)!), 2f, now);
            return Held(_seen && !GameUI.dialogManager.IsActive && AllWizards(p => !Paused(p)), 2f, now);
        }

        protected bool Altar(float now)
        {
            if (_loads > _loadsBefore || LoadingScreen.loading) return ArrivedWithoutWizards(CreditsScene);
            // The altar itself has no Awake or Start to note it by.
            NextLevelLoader? loader = SceneThings.All<NextLevelLoader>().FirstOrDefault(l => l.GetComponentInParent<EndingAltar>() != null);
            if (loader != null) WalkAndInteract(loader.transform.position, _altarTaker, now);
            return false;
        }

        // Every player presses a button to skip them, and must then see the summary of the run that was won.
        protected bool SkipCredits(float now)
        {
            if (!_isHost && !NetManager.IsConnected) { Fail("left the session"); return false; }
            var credits = SceneThings.All<Credits>().FirstOrDefault();
            if (credits == null) return false;
            if (!_seen)
            {
                _seen = true;
                if (Credits.transitionToTitle) Wrong("the credits lead to the title screen");
                if (!Item.IsUnlocked(PlayerWinItem.staticID, false)) Wrong("the winner's relic is not unlocked");
                else if (Fields(SaveSandbox.ReloadFromDisk())["items"] != Fields(SaveSandbox.Fingerprint())["items"]) Wrong("the winner's relic is not in the save");
                if (UnlocksInSave() <= _unlocksBefore) Wrong($"the ending gave no arcana to this save: {_unlocksBefore} before, {UnlocksInSave()} now");
            }
            var running = Traverse.Create(credits);
            if (!running.Field("transitionToNextScene").GetValue<bool>())
            {
                ScriptedKeyboard.Active = true;
                _tap = "Confirm";
                return false;
            }
            if (!Held(running.Field("transitionCalled").GetValue<bool>() && SummaryStands(), 3f, now)) return false;
            if (!_ownDone)
            {
                CheckSummary();
                _report = TimesInSummary();
            }
            return true;
        }

        // The host goes on from the summary. In the museum everybody wakes up to a talk on their own screen.
        protected bool Epilogue(float now)
        {
            if (_loads == _loadsBefore)
            {
                if (_isHost && !LoadingScreen.loading) _tap = "Confirm";
                return false;
            }
            HostJoinsAgain(_start, now);
            if (_stopped || SceneName != EpilogueScene) return false;
            var museum = SceneThings.All<Epilogue>().FirstOrDefault();
            if (museum == null) return false;
            if (DialogManager.dialogInProgress) _seen = true;
            bool awake = Traverse.Create(museum).Field("wakeUpEventDone").GetValue<bool>();
            if (!_ownDone && awake && !_seen) Wrong("no talk on this screen");
            string pictures = PicturesIn(museum);
            _report = MuseumLooks(museum);
            bool done = Held(Ready && awake && !DialogManager.dialogInProgress && AllWizards(p => !Paused(p)), 2f, now);
            if (done && !_ownDone && Traverse.Create(museum).Field("winnerData").GetValue<PlayerRunData>() == null) Wrong("the museum knows no winner");
            if (done && !_ownDone)
                foreach (string who in MuseumPictures)
                    if (who != "" && pictures.IndexOf(who, System.StringComparison.OrdinalIgnoreCase) < 0) Wrong($"no picture of {who}: {pictures}");
            return done;
        }

        /// <summary>All that the museum shows of the run, the same on every screen.</summary>
        protected static string MuseumLooks(Epilogue museum)
        {
            var at = Traverse.Create(museum);
            var winner = at.Field("winnerData").GetValue<PlayerRunData>();
            string Outfit(string field, PlayerRunData? run) =>
                at.Field(field).GetValue<Transform>().GetComponent<SpriteRenderer>().material.GetFloat("_PaletteIndex") + (run != null && run.outFitEnhanced ? "+" : "");
            string Icon(Transform? place) =>
                place == null ? "none" : !place.gameObject.activeInHierarchy ? "-" : place.GetComponent<SpriteRenderer>() is { } icon && icon.sprite != null ? icon.sprite.name : "empty";
            string IconAt(string field) => Icon(at.Field(field).GetValue<Transform>());

            string looks = $"{NameWinner(winner)} pictures {PicturesIn(museum)}"
                + $" outfit {Outfit("outfitSpriteTrans", winner)} relic {IconAt("relicSpriteTrans")} arcana {IconAt("startBasicSpriteTrans")},{IconAt("startDashSpriteTrans")},"
                + $"{IconAt("startStandardSpriteTrans")},{IconAt("startSigntaureSpriteTrans")}"
                + " found " + string.Join(",", at.Field("spellRoomIconSprites").GetValue<SpriteRenderer[]>().Select(icon => Icon(icon.transform)).ToArray())
                + " relics " + string.Join(",", (at.Field("relicRoomTrans").GetValue<Transform[]>() ?? new Transform[0]).Select(Icon).ToArray());
            looks += at.Field("otherDataTrans").GetValue<Transform>().gameObject.activeSelf
                ? $" friend {Outfit("otherOutfitSpriteTrans", winner != null ? RunData.GetOtherData(winner.playerID) : null)},{IconAt("otherSignatureSpriteTrans")},{IconAt("otherRelicSpriteTrans")}" : " no friend";
            var clock = museum.transform.Find("PlayerData/DigitalClock/Time");
            return looks + " time " + string.Join(":", new[] { "Hours", "Minutes", "Seconds" }.Select(part => clock.Find(part).GetComponent<Text>().text).ToArray());
        }

        protected static string PicturesIn(Epilogue museum) =>
            string.Join(",", Traverse.Create(museum).Field("npcPaintingSprites").GetValue<SpriteRenderer[]>()
                .Where(p => p != null && p.sprite != null).Select(p => p.sprite.name).ToArray());

        /// <summary>Whom the epilogue must show, on every screen: a part of the picture's name each.</summary>
        protected virtual string[] MuseumPictures => new string[0];

        protected bool BackToTitle(float now)
        {
            TakePortal(TitleScene, _museumGuide, now);
            bool together = _isHost ? NetManager.PeerSlotCount == Players - 1 : NetManager.IsConnected;
            return Held(_loads > _loadsBefore && SceneName == TitleScene && !LoadingScreen.loading && together, 2f, now);
        }
    }
}
#endif
