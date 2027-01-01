#if DEBUG
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // Joining, dropping out, coming back and the host leaving, after a won run. The host goes from the own
    // room straight into the ending; how a run is won is in playthrough.
    //
    //   drop-ending (3)            slot 2 loses the connection while the last boss talks to it. It comes back by
    //                              itself into the ending and takes the altar. One arcana, not one per visit.
    //   drop-credits (2)           lost in the credits: it waits at the title screen, is told why, and arrives in
    //                              the museum, which still shows the run
    //   drop-epilogue (2)          lost in the museum: same wizard, the museum shows the run
    //   join-credits (3)           somebody new joins in the credits and arrives in the museum with the others, which shows it the same
    //   join-epilogue (3)          somebody new joins in the museum
    //   host-leaves-ending (3)     slot 1 has left; the host quits while slot 2 still reads: it is told, keeps
    //                              relic and arcana, and can go on at the title screen
    //   host-leaves-credits (3)    the same from the credits, where slot 1 waits in the summary and the summary of
    //                              slot 2 opens just as the connection ends. None may stay open.
    //   altar-while-reading (2)    the host takes the altar while the guest reads
    //   ending-gap (3)             slot 1 has left, slot 2 wins: the relic is shown over its wizard
    //   ending-together (2)        both wizards come onto the strip before the throne in one physics step of the host: the bosses appear and
    //                              talk once, and nobody stays Paused. Elsewhere one wizard walks up alone, and the strip is off for the second.
    //                              Without the fix: in BossRoomGathering.cs let StartsOnce return true. Expected then: two-cross-at-once fails,
    //                              "the bosses began to talk more than once".
    //
    // What the ending gave, and that the museum's arcana are not kept, is looked up in every save on the disk.
    [Scenario("drop-ending", (int)Case.DropEnding)]
    [Scenario("drop-credits", (int)Case.DropCredits)]
    [Scenario("drop-epilogue", (int)Case.DropEpilogue)]
    [Scenario("join-credits", (int)Case.JoinCredits)]
    [Scenario("join-epilogue", (int)Case.JoinEpilogue)]
    [Scenario("host-leaves-ending", (int)Case.HostLeavesEnding)]
    [Scenario("host-leaves-credits", (int)Case.HostLeavesCredits)]
    [Scenario("altar-while-reading", (int)Case.AltarWhileReading)]
    [Scenario("ending-gap", (int)Case.Gap)]
    [Scenario("ending-together", (int)Case.Together)]
    internal sealed class AfterWinProof : EndingRun
    {
        private enum Case { DropEnding, DropCredits, DropEpilogue, JoinCredits, JoinEpilogue, HostLeavesEnding, HostLeavesCredits, AltarWhileReading, Gap, Together }

        private const byte RejoinTimeSetting = 8;
        private const int RejoinSec = 120;
        private const string LeaveStep = "friend-leaves", JoinStep = "friend-joins", DropStep = "drop-and-return", HostStep = "host-leaves";
        private const string WaitNotice = "Your friends are watching a cutscene";
        private const float NoticeSec = 3f;
        private const float RunSec = 1234.56f; // no floor is played, so the clock of the run stands at zero; the host sets this one
        private const float MessageSec = 5f; // no reconnecting and no summary may start in this time

        private static readonly HashSet<int> _crossed = new HashSet<int>(); // slots, in the physics step _crossedAt
        private static float _crossedAt;
        private static int _mostAtOnce;

        private static bool _summaryAsItEnds; // open the summary when the way to the title screen begins

        private readonly Case _case;
        private readonly int _friend; // slot of the one who drops out, or leaves and may join again as somebody new
        private readonly int _winner;
        private readonly int _rejoinTimeBefore;
        private int _skillsBefore, _signaturesBefore;
        private bool _relicBefore;
        private string _runsBefore = "";

        public AfterWinProof(IScenarioHost host, int which) : base(host, "after-win", PlayersIn((Case)which), totalLimitSec: 540f)
        {
            _case = (Case)which;
            bool gap = _case == Case.Gap || _case == Case.HostLeavesEnding;
            _friend = gap || _case == Case.DropCredits || _case == Case.DropEpilogue ? 1 : 2;
            _winner = gap ? 2 : 1;
            _altarTaker = _case == Case.AltarWhileReading ? 0 : _winner;
            if (_case == Case.DropEnding) _altarTaker = _friend;
            if (_case == Case.DropEnding || _case == Case.HostLeavesEnding) _slowReader = 2;
            if (_case == Case.AltarWhileReading) _slowReader = 1;
            F4Notices.Apply();
            _summaryAsItEnds = false;
            _crossed.Clear();
            _mostAtOnce = 0;
            if (_case == Case.Together)
                F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(EndingRoomEventHandler), "OnTriggerEnter2D"),
                    prefix: new HarmonyMethod(typeof(AfterWinProof), nameof(Crosses)) { priority = Priority.First });
            if (_case == Case.HostLeavesCredits)
                F4Patches.Harmony.Patch(AccessTools.Method(typeof(GameController), "LoadLevel"),
                    postfix: new HarmonyMethod(typeof(AfterWinProof), nameof(LoadLevelPostfix)));
            if (_isHost)
            {
                _rejoinTimeBefore = Settings.GetInt(RejoinTimeSetting);
                Settings.Set(RejoinTimeSetting, RejoinSec);
            }

            var steps = new List<Step>
            {
                new Step("join", 100f, Join),
                new Step("start", 80f, now => InOwnRoom(_start, now)),
                new Step("change-arcana", 25f, ChangeAndCount),
            };
            if (gap || _case == Case.JoinCredits || _case == Case.JoinEpilogue) steps.Add(new Step(LeaveStep, 40f, FriendLeaves));
            steps.Add(new Step("run", 20f, now => Elsewhere || BeginRun(now)));
            steps.Add(new Step("win", 60f, now => Elsewhere || Win(now)));
            steps.AddRange(StepsAfterWin());
            Steps = steps.ToArray();
        }

        private static int PlayersIn(Case which) =>
            which == Case.DropCredits || which == Case.DropEpilogue || which == Case.AltarWhileReading || which == Case.Together ? 2 : 3;

        private IEnumerable<Step> StepsAfterWin()
        {
            var ending = new Step("ending", 120f, now => Elsewhere || Ending(now));
            var altar = new Step("altar", 60f, now => Elsewhere || Altar(now));
            var credits = new Step("credits", 60f, now => Elsewhere || SkipCredits(now));
            var epilogue = new Step("epilogue", 90f, now => Elsewhere || Epilogue(now));
            var museum = new Step("museum", 90f, now => Elsewhere || StraightToMuseum(now));
            var saves = new Step("saves", 20f, CheckUnlocks, needed: false);
            var leave = new Step("leave", 25f, Leave);
            switch (_case)
            {
                case Case.DropEnding:
                    return new[] { ending, new Step(DropStep, 90f, DropInEnding), altar, credits, epilogue, saves, leave };
                case Case.DropCredits:
                    return new[] { ending, altar, new Step(DropStep, 90f, DropInCredits), new Step("credits", 60f, now => WithoutSummary(_friend) || SkipCredits(now)), epilogue, saves, leave };
                case Case.DropEpilogue:
                    return new[] { museum, new Step(DropStep, 90f, DropInEpilogue), saves, leave };
                case Case.JoinCredits:
                    return new[] { ending, altar, new Step(JoinStep, 60f, JoinInCredits), credits, new Step("epilogue", 90f, EpilogueWithFriend), saves, leave };
                case Case.JoinEpilogue:
                    return new[] { museum, new Step(JoinStep, 90f, JoinInEpilogue), saves, leave };
                case Case.Together:
                    return new[] { new Step("two-cross-at-once", 120f, CrossTogether), leave };
                case Case.HostLeavesEnding:
                    return new[] { ending, new Step(HostStep, 60f, now => Elsewhere || HostLeaves(now)) };
                case Case.HostLeavesCredits:
                    // Slot 2 is still looking at them.
                    return new[] { ending, altar, new Step("credits", 60f, now => WithoutSummary(2) ? SceneName == CreditsScene : SkipCredits(now)), new Step(HostStep, 60f, HostLeaves) };
                default:
                    return new[] { ending, altar, credits, epilogue, saves, leave };
            }
        }

        protected override bool MayBeOffline =>
            base.MayBeOffline || StepName == DropStep || StepName == LeaveStep || StepName == JoinStep || Absent.Contains(_slot);

        // Who does not read goes on not reading until the line breaks, the host leaves or the altar is taken.
        protected override bool TalksItself => base.TalksItself || _slot == _slowReader && (StepName == HostStep || StepName == DropStep && !_acted);

        protected override void StepBegins()
        {
            if (_case == Case.DropEnding && StepName == "altar") _slowReader = -1; // back, and reads like everybody
        }

        protected override void CleanUp()
        {
            _summaryAsItEnds = false;
            if (_isHost) Settings.Set(RejoinTimeSetting, _rejoinTimeBefore);
        }

        // The player who has left goes along with the steps of the others.
        private bool Elsewhere
        {
            get
            {
                if (!Absent.Contains(_slot)) return false;
                _report = NotHere;
                return true;
            }
        }

        // This player has no summary of the run on the screen yet: nothing to compare with the host's.
        private bool WithoutSummary(int slot)
        {
            if (_slot != slot) return false;
            _report = NotHere;
            return true;
        }

        // -- Up to the ending ---------------------------------------------------------------------

        private bool ChangeAndCount(float now)
        {
            if (!ChangeArcana(now)) return false;
            if (_ownDone) return true;
            _skillsBefore = CountOf(_saveInHub, "skills");
            _signaturesBefore = CountOf(_saveInHub, "signatures");
            _relicBefore = Item.IsUnlocked(PlayerWinItem.staticID, false);
            _runsBefore = BestRunTimes();
            _unlocksBefore = _skillsBefore + _signaturesBefore;
            return true;
        }

        private static int CountOf(Dictionary<string, string> save, string what) => int.Parse(save[what].Split(':')[1]);

        private bool FriendLeaves(float now)
        {
            if (_slot == _friend)
            {
                if (Once(now, 2f)) GameController.LoadLevel(TitleScene);
                if (!Held(_acted && AtTitle && NetManager.State == ConnectionState.Idle, 2f, now)) return false;
                if (!_ownDone && ReconnectFlow.Active) Wrong("tries to reconnect to a game it has left");
                // From here on somebody else, as the host tells players apart.
                AccessTools.Field(typeof(NetManager), "_sessionToken").SetValue(null, 0UL);
                Absent.Add(_friend);
                return Elsewhere;
            }
            bool gone = Wizard(_friend) == null && !(_isHost && NetManager.IsSlotConnected(_friend));
            if (!Held(gone, 1f, now)) return false;
            Absent.Add(_friend);
            _report = Looks();
            return true;
        }

        // As on the way from the hub to the first floor, so that there is a run which somebody has won.
        private bool BeginRun(float now)
        {
            if (Once(now, 1f))
            {
                RunData.InitRun();
                foreach (var wizard in RunData.prdDict) wizard.Value.winTokenCount = wizard.Key == _winner ? 2 : 1;
                if (_isHost) GameController.totalTime = RunSec; // guests hear of it as in every run
            }
            if (!_acted) return false;
            _report = $"{RunData.prdDict.Count} in the run, {NameWinner(RunData.GetWinnerData())}";
            return true;
        }

        private bool Win(float now)
        {
            if (_isHost && SceneName == RoomScene && Once(now, 2f)) GameController.LoadLevel(EndingScene);
            if (_isHost && SceneName == EndingScene)
            {
                RunData.reqItemStoreFound = true; // as if the party had bought a relic
                NoteARun();
            }
            return Held(Arrived(EndingScene), 1f, now);
        }

        // On the host alone, once the game has closed its notes: whatever another museum shows of it has come from there.
        private void NoteARun()
        {
            var winner = RunData.prdDict[_winner];
            winner.startOutfit = "Patience";
            winner.outFitEnhanced = true;
            winner.startItem = MaxHealthUpOnHeal.staticID;
            winner.endSpellStock = "UseShockNova";
            winner.endSpellList = new List<string> { "UseIceChakram", "EarthDash" };
            winner.endRelicList = new List<string> { ArcanaBalancer.staticID, DamageUpWithKills.staticID };
            RunData.GetOtherData(_winner).startItem = DamageUpWithKills.staticID;
        }

        // Also for somebody new, who knows of the run only what the host tells.
        protected override string[] MuseumPictures => new[] { "ItemMerchant" };

        // -- Two at once ----------------------------------------------------------------------------

        // Before the mod's own look at it, which may leave the game's code out.
        private static void Crosses(Collider2D __0)
        {
            if (__0.gameObject.tag != "Player" || __0.gameObject.name != "AllyFloorContact" && __0.gameObject.name != "IgnoreFloorContact") return;
            var wizard = __0.transform.parent.GetComponent<Player>();
            if (wizard == null) return;
            if (_crossedAt != Time.fixedTime) _crossed.Clear();
            _crossedAt = Time.fixedTime;
            _crossed.Add(wizard.playerID);
            _mostAtOnce = Mathf.Max(_mostAtOnce, _crossed.Count);
        }

        // The host puts both onto the strip in one frame. On the guest's screen they come with the host's news, together or not.
        private bool CrossTogether(float now)
        {
            var room = SceneThings.All<EndingRoomEventHandler>().FirstOrDefault();
            if (room == null || !Ready) return false;
            var strip = room.GetComponent<BoxCollider2D>();
            if (strip.enabled)
            {
                _talks.Clear();
                if (_isHost && Once(now, 2f))
                {
                    Vector2 middle = strip.bounds.center;
                    Vector2 aside = Vector2.right * Mathf.Min(0.5f, strip.bounds.extents.x * 0.5f);
                    Place(Wizard(0)!, middle - aside);
                    Place(Wizard(1)!, middle + aside);
                }
                return false;
            }
            if (!_seenToo)
            {
                _seenToo = true;
                _host.Note("crossed-at-once", $"{_mostAtOnce} wizards in one physics step");
                if (_isHost && _mostAtOnce < 2) Wrong("the two did not cross the strip in one physics step: nothing was tested");
            }
            return Ending(now);
        }

        // -- Dropping out ---------------------------------------------------------------------------

        private bool DropInEnding(float now)
        {
            if (!DropAndReconnect(now, _friend)) return false;
            bool asBefore = SceneName == EndingScene && Ready && !DialogManager.dialogInProgress && !GameUI.dialogManager.IsActive
                && AllWizards(p => !Paused(p) && BasicOf(p) == NewBasic == (p.playerID != 0));
            if (!Held(asBefore, 3f, now)) return false;
            _report = Looks();
            return true;
        }

        private bool DropInCredits(float now)
        {
            if (!DropAndReconnect(now, _friend)) return false;
            return _slot == _friend ? WaitsAtTitle(now) : Held(SceneName == CreditsScene && !LoadingScreen.loading, NoticeSec, now);
        }

        private bool DropInEpilogue(float now)
        {
            if (!DropAndReconnect(now, _friend)) return false;
            return _slot == _friend ? Epilogue(now) : InMuseum(now);
        }

        // There are no wizards in the credits, so whoever joins waits for the scene after them.
        private bool WaitsAtTitle(float now) =>
            Held(AtTitle && NetManager.IsConnected && F4Notices.ContainsSub(WaitNotice), NoticeSec, now);

        // -- Joining ----------------------------------------------------------------------------------

        private bool FriendIsIn(float now)
        {
            if (_slot != _friend) return !_isHost || NetManager.IsSlotConnected(_friend);
            Dial(now);
            if (!F4Mesh.Joined(false, 0)) return false;
            if (NetManager.OwnSlot == _friend) return true;
            Fail($"joined as slot {NetManager.OwnSlot}, not in the free place {_friend}");
            return false;
        }

        private bool JoinInCredits(float now)
        {
            if (!FriendIsIn(now)) return false;
            if (_slot != _friend) return Held(SceneName == CreditsScene && !LoadingScreen.loading, NoticeSec, now);
            _report = NotHere;
            return WaitsAtTitle(now);
        }

        private bool EpilogueWithFriend(float now)
        {
            Absent.Clear();
            return Epilogue(now);
        }

        private bool JoinInEpilogue(float now)
        {
            Absent.Clear();
            if (!FriendIsIn(now)) return false;
            return _slot == _friend ? Epilogue(now) : InMuseum(now);
        }

        // -- The museum -------------------------------------------------------------------------------

        // Without altar and credits; leaving the ending gives what it gives.
        private bool StraightToMuseum(float now)
        {
            if (_isHost && SceneName == EndingScene && Once(now, 2f)) GameController.LoadLevel(EpilogueScene);
            return Epilogue(now);
        }

        // Those who were there already. Nobody has to wait for the talk on another screen for good.
        private bool InMuseum(float now)
        {
            // The same report as in Epilogue: who came back or joined must see the same museum.
            var museum = SceneThings.One<Epilogue>();
            if (museum != null) _report = MuseumLooks(museum);
            return Held(SceneName == EpilogueScene && Ready && !DialogManager.dialogInProgress && AllWizards(p => !Paused(p)), 3f, now);
        }

        // -- The host leaves ----------------------------------------------------------------------------

        private static void LoadLevelPostfix(string givenLevelName)
        {
            if (!_summaryAsItEnds || givenLevelName != TitleScene || SceneName != CreditsScene) return;
            _summaryAsItEnds = false;
            GameUI.deathSummary.Activate(0f);
            Plugin.Log.LogInfo("[AUTOTEST] the summary opens as the connection ends");
        }

        private bool HostLeaves(float now)
        {
            if (_isHost)
            {
                if (Once(now, 3f) && !SessionEndProof.SayGoodbyeAsOnQuit()) Wrong("Quit does not say goodbye");
                return Held(_acted && NetManager.State == ConnectionState.Idle, 1f, now);
            }
            if (_case == Case.HostLeavesCredits && _slot == 2 && Once(now, 0f)) _summaryAsItEnds = true;
            if (ReconnectFlow.Active) { Fail("tries to reconnect to a host who left"); return false; }
            if (_seen) return !LobbyScreen.IsOpen;

            bool told = AtTitle && LobbyScreen.Current == LobbyScreen.View.Message;
            if (!Held(told, MessageSec, now)) return false;
            _seen = true;
            if (LobbyScreen.StatusText != HostLeftNotice.Text) Wrong($"reads \"{LobbyScreen.StatusText}\"");
            if (NetManager.State != ConnectionState.Idle) Wrong("the session is not over");
            if (Time.timeScale != 1f || PauseSync.WorldPaused) Wrong("the game stands still");
            if (GameUI.dialogManager.IsActive) Wrong("the talk is still open");
            if (Traverse.Create(GameUI.deathSummary).Field("bgImage").GetValue<UnityEngine.UI.Image>().enabled) Wrong("the summary is still open");
            if (_summaryAsItEnds) Wrong("the summary never opened as the connection ended");
            CheckUnlocks(now);
            if (!LobbyScreen.Choose("Back")) Wrong("the message has no Back");
            return false;
        }

        private static bool AtTitle => SceneName == TitleScene && !LoadingScreen.loading;

        // -- The save ---------------------------------------------------------------------------------------

        // The relic and one arcana for whoever was in the ending, however often; nothing for the others.
        private bool CheckUnlocks(float now)
        {
            if (_ownDone) return true;
            CompareSave();
            var save = Fields(SaveSandbox.ReloadFromDisk());
            int skills = CountOf(save, "skills") - _skillsBefore, signatures = CountOf(save, "signatures") - _signaturesBefore;
            string gained = $"{skills} arcana and {signatures} signatures more than before";
            _host.Note("gained", gained);
            bool wasThere = _slot != _friend || _case != Case.JoinCredits && _case != Case.JoinEpilogue && _case != Case.Gap;
            bool one = skills >= 0 && skills <= 1 && signatures >= 0 && signatures <= 1 && skills + signatures > 0;
            if (wasThere ? !one : skills != 0 || signatures != 0) Wrong("this save has " + gained);
            bool relic = Item.IsUnlocked(PlayerWinItem.staticID, false);
            if (relic != (wasThere || _relicBefore)) Wrong(wasThere ? "the winner's relic is not unlocked" : "has the relic of a run it was not in");
            if (!wasThere && BestRunTimes() != _runsBefore) Wrong($"has the run it was not in among its {BestRunTimes()}, before {_runsBefore}");
            if (!wasThere && save["items"] != _saveInHub["items"]) Wrong("has relics of a run it was not in");
            if (save["items"] != Fields(SaveSandbox.Fingerprint())["items"]) Wrong("the relics on the disk are not those of the game");
            return true;
        }
    }
}
#endif
