#if DEBUG
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;
using Object = UnityEngine.Object;

namespace WolMultiplayer.AutoTest
{
    // guards: things that go wrong too rarely to wait for them, so each is brought about here, in the hub.
    //
    //   both   the display of the connection says what it should; the messages that go out on a clock do not go
    //          out more often when they are asked for more often; the keys are read while no camera exists;
    //          nobody can join on the same couch (their wizard would have no input, and nothing would save it);
    //          the last 30 seconds are saved, away from the game's thread, as a complete file;
    //          a shot that touches two walls in one physics step ends once (WallContacts);
    //          the camera's shaking in the middle of an attack does not move the dice of that attack on (shaking-takes-no-dice), nor does a sound in it (sounds-take-no-dice).
    //          Without the fix: in AttackDice.cs, begin CameraHasShaken with "return;". Expected then: only that one fails;
    //          a loadout that this game cannot give is tried three times, not for ever, and the real one works again
    //   guest  a broom sets off as the host says also when the news comes before the game has made its notes, and nothing fails
    //          Without the fix: in BroomSync.cs, Tick, show the news without looking for the notes. Expected then: broom-waits-for-its-notes fails.
    //   host   a wizard that fell and is sent back over a pit comes back on firm ground
    //          Before that it falls once as in the game, for 1.35 s, and its copy on the guest's screen falls too and does not fly about
    //          (stays-near-the-pit). The fall over the pit is over within 2 ms: no guest ever saw it, and the check passed on nothing.
    //          Without the fix: in Network/PlayerStateSync.cs leave out LetFall(p). Expected then: stays-near-the-pit fails on the guest;
    //          a banker's trade reaches the guest although a relic takes all the platinum it pays, and leaves the gold that
    //          came in while the news of it was on its way (guest: trade-takes-what-was-given).
    //          Without the fix: in NpcOwnershipPatch.ApplyBankerTrade withdraw the whole balance. Expected then: 0 left;
    //          a guest whose trade the host refuses has its gold back (refused-trade-costs-nothing).
    //          Without the fix: in NpcOwnershipPatch.SettleBankerTrade, no GoldBalance.TellAgain. Expected then: 0 gold on the guest;
    //          a wizard that is not finished does not stop the next floor from loading, for anybody,
    //          and neither does the map on the loading screen when it fails
    [Scenario("guards", 1)]
    internal sealed class GuardsProof : HubScenario
    {
        private const string Floor = "Ice", PlatinumEater = "NoPlatinumDamageUp", NoArcana = "AutoTestNoSuchArcana";
        private const int Gold = 1000, BankerPays = 90, PickedUp = 7, TriesAllowed = 3;
        private const float DisplayAt = 1f, LoadoutAt = 2f, LoadoutSeenAt = LoadoutAt + 7f, LoadoutBackAt = LoadoutSeenAt + 3f;
        private const float FallAt = LoadoutBackAt + 1f, FallAheadSec = 0.5f; // the guest looks before the host's falls
        private const float PitAt = FallAt + FallAheadSec + 4f, PitSeenAt = PitAt + 5f;
        private const float RelicAt = PitSeenAt + 1f, RefusedAt = RelicAt + 1.5f, RefusedSeenAt = RefusedAt + 1f, TradeAt = RefusedSeenAt + 1f, TradeSeenAt = TradeAt + 3f, LoadAt = TradeSeenAt + 2f;
        private const float FloorSec = 90f;

        private static Player? _dressed; // whose loadout is counted
        private static int _tries;
        private static Vector2? _sentTo;

        private int _step;
        private byte[] _loadout = new byte[0];
        private GameObject? _pit;
        private int _platinumBefore, _faultsBefore;
        private static int _leftAfterTrade;
        private Vector2 _stoodAt;
        private float _flew;
        private bool _hasFallen, _fell; // host: let fall; here: seen to fall
        private const float FlewAllowed = 10f; // the place it was sent to is 6 away

        public GuardsProof(IScenarioHost host, int guests) : base(host, guests) { }

        private int OtherSlot => IsHost ? 1 : 0;
        private static Player Wizard(int slot) => GameController.playerScripts[slot];

        protected override bool Act(float now)
        {
            float t = now - PhaseStart;
            bool At(int step, float at)
            {
                if (_step != step || t < at) return false;
                _step++;
                return true;
            }
            if (At(0, DisplayAt))
            {
                CheckDisplay(); CheckClocks(); CheckNoCamera(); CheckCouch(); CheckShot(); CheckShake();
                _recorderBefore = Settings.GetBool(ProblemRecorder);
                Settings.Set(ProblemRecorder, true);
            }
            if (At(1, LoadoutAt)) { GiveImpossibleLoadout(); if (!IsHost) HideNotes(now); }
            if (At(2, LoadoutSeenAt)) { CheckTries(); SaveProblem(); }
            if (At(3, LoadoutBackAt)) { CheckLoadoutBack(); CheckProblemSaved(); }
            WatchBroom(now);
            if (IsHost && !_hasFallen && _step == 4 && t >= FallAt + FallAheadSec) LetFall();
            if (At(4, PitAt) && IsHost) FallOverPit();
            if (_step == 4 || _step == 5) WatchFall(t);
            if (At(5, PitSeenAt))
            {
                if (IsHost) CheckOutOfPit();
                // A guest's copy once flew its own way back, 35 units off.
                Check("stays-near-the-pit", _fell && _flew < FlewAllowed, $"at most {_flew:F1} units from where it stood, {(_fell ? "after a fall" : "but it never fell here, which proves nothing")}");
            }
            if (At(6, RelicAt))
            {
                // Long before the trade: its news can be here before this screen's own TradeAt.
                _platinumBefore = GameController.totalPlat;
                if (IsHost) PrepareTrade(); else PickUpDuringTrade();
            }
            if (At(7, RefusedAt) && !IsHost) AskForRefusedTrade(); // the host has told what is in the purse, and would not by itself
            if (At(8, RefusedSeenAt))
                Check("refused-trade-costs-nothing", Player.goldWallet.balance == Gold, $"{Player.goldWallet.balance} of {Gold} gold in the purse");
            if (At(9, TradeAt) && IsHost) Trade();
            // The map fails on a guest as soon as the host loads, which can be before this screen's own LoadAt.
            if (At(10, TradeSeenAt))
            {
                CheckTrade();
                _faultsBefore = NetManager.HandlerFaults;
                Plugin.Log.LogInfo("[AUTOTEST] note provokes loading map"); // read by scripts/run-autotest.ps1
            }
            if (At(11, LoadAt) && IsHost) LoadWithUnfinishedWizard();
            return _step == 12 && FloorLoaded(t);
        }

        // ---- both ----

        private void CheckDisplay()
        {
            var display = SceneThings.One<ConnectionHud>();
            string text = display == null ? "no display"
                : ((GUIContent)AccessTools.Field(typeof(ConnectionHud), "_content").GetValue(display)).text;
            Check("connection-display", display != null && display.enabled && (IsHost ? text == "2 players" : text.EndsWith(" ms")), $"\"{text}\"");
        }

        // Asked for several times in one frame, as at several hundred frames a second.
        private void CheckClocks()
        {
            const int Asked = 10;
            if (IsHost)
            {
                FieldInfo number = AccessTools.Field(typeof(PlayerStateSync), "_number");
                int before = System.Convert.ToInt32(number.GetValue(null));
                AccessTools.Field(typeof(PlayerStateSync), "_nextSendAt").SetValue(null, 0f); // one is due now, or none might be sent at all
                for (int i = 0; i < Asked; i++) PlayerStateSync.HostSend();
                int sent = (System.Convert.ToInt32(number.GetValue(null)) - before) & 0xFFFF;
                // One that is late may be made up for.
                Check("states-by-the-clock", sent >= 1 && sent <= 2, $"asked {Asked} times in a frame, sent {sent}");
            }
            FieldInfo next = AccessTools.Field(typeof(PlayerConfigSync), "_nextUpdate");
            next.SetValue(null, 0f);
            PlayerConfigSync.Update();
            float due = (float)next.GetValue(null);
            PlayerConfigSync.Update();
            Check("loadout-by-the-clock", due > Time.unscaledTime && (float)next.GetValue(null) == due, $"compared again in {due - Time.unscaledTime:F2}s");
        }

        // As in the frames of a level change. All within this frame, so that nothing else misses the camera.
        private void CheckNoCamera()
        {
            Camera camera = Camera.main;
            string problem = "";
            camera.enabled = false;
            bool gone = Camera.main == null;
            try { AccessTools.Method(typeof(InputCapture), "CaptureLocalPlayerInput").Invoke(null, null); }
            catch (TargetInvocationException e) { problem = e.InnerException!.ToString(); }
            finally { camera.enabled = true; }
            Check("keys-without-camera", gone && problem == "", gone ? problem == "" ? "read" : problem : "there is another camera");
        }

        // What the game's own join panel does when somebody presses Confirm on a free controller.
        private void CheckCouch()
        {
            var panel = CharacterSelectUI.P2CharacterSelectUI;
            if (panel == null) { Check("nobody-joins-on-the-couch", false, "nothing was tested: there is no join panel"); return; }
            FieldInfo pressed = AccessTools.Field(typeof(PlayerCharacterSelectUI), "currentController");
            object before = pressed.GetValue(panel);
            object keyboard = Rewired.ReInput.controllers.Keyboard;
            pressed.SetValue(panel, keyboard);
            bool joined = (bool)AccessTools.Method(typeof(PlayerCharacterSelectUI), "ClaimInputDevice").Invoke(panel, null);
            // The game refuses a keyboard that somebody has already, and forgets it then. The mod says no before the game asks.
            bool byTheMod = keyboard != null && ReferenceEquals(pressed.GetValue(panel), keyboard);
            pressed.SetValue(panel, before);
            Check("nobody-joins-on-the-couch", !joined && byTheMod, $"Confirm on the second join panel: joined={joined}, refused by the mod={byTheMod}");
        }

        private const byte ProblemRecorder = 7;
        private const uint ProblemId = 0x00607A8D;
        private bool _recorderBefore, _savedAtOnce;
        private bool? _saved;

        private void SaveProblem()
        {
            if (!Diagnostics.SyncRecorder.CanSaveRecent) return;
            Diagnostics.SyncRecorder.SaveRecent(ProblemId, saved => _saved = saved);
            _savedAtOnce = _saved != null; // then the game had waited for the disk
        }

        private void CheckProblemSaved()
        {
            Settings.Set(ProblemRecorder, _recorderBefore);
            string folder = Path.Combine(BepInEx.Paths.BepInExRootPath, "wol-recordings");
            string? file = Directory.Exists(folder) ? Directory.GetFiles(folder, $"*_dump{ProblemId:x8}.wolrec").FirstOrDefault() : null;
            string[] lines = file != null ? File.ReadAllLines(file) : new string[0];
            Check("problem-saved", _saved == true && !_savedAtOnce && lines.Length > 10 && lines[lines.Length - 1].EndsWith("end\t-"),
                $"told: {_saved?.ToString() ?? "nothing"}, in the same frame: {_savedAtOnce}, {lines.Length} lines");
            if (file != null) File.Delete(file); // it is not part of this run's recordings
        }

        private void GiveImpossibleLoadout()
        {
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(PlayerConfigSync), "GiveArcana"),
                prefix: new HarmonyMethod(typeof(GuardsProof), nameof(CountTry)));
            _dressed = Wizard(OtherSlot);
            PlayerConfig real = PlayerConfigSync.ConfigOf(_dressed);
            real.DisplayName = PlayerConfigSync.NameOf(OtherSlot);
            _loadout = real.Serialize();
            PlayerConfig impossible = PlayerConfig.Parse(_loadout);
            impossible.Arcana[2].Id = NoArcana;
            _tries = 0;
            PlayerConfigSync.OnReceived(impossible.Serialize());
        }

        // ---- guest ----

        private const string Notes = "MusicNoteEmitter";
        private const float HiddenSec = 0.5f, BroomSec = 1f;
        private static readonly FieldInfo PoolsOf = AccessTools.Field(typeof(GenericDictionary), "_dict");
        private readonly System.Collections.Generic.Dictionary<string, object> _hidden = new System.Collections.Generic.Dictionary<string, object>();
        private float _hiddenAt = -1f;
        private int _broomFaults, _shownBefore;
        private bool _setOffEarly;

        // As for whoever has just joined: the brooms are there and the effects are not.
        private void HideNotes(float now)
        {
            if (!BroomSync.AnyBroom(out int broom, out Vector2 at)) { Check("broom-waits-for-its-notes", false, "there is no broom"); return; }
            var pools = (System.Collections.IDictionary)PoolsOf.GetValue(PoolManager.pools);
            foreach (string name in new[] { Notes, Notes + "Pool" })
                if (pools.Contains(name)) { _hidden[name] = pools[name]; pools.Remove(name); }
            _broomFaults = NetManager.HandlerFaults;
            _shownBefore = BroomSync.Shown;
            _hiddenAt = now;
            BroomSync.Hear(new BroomRoam { Broom = broom, X = at.x, Y = at.y, Seed = 1, WayX = 1f });
        }

        private void WatchBroom(float now)
        {
            if (_hiddenAt < 0f) return;
            if (_hidden.Count > 0)
            {
                _setOffEarly |= BroomSync.Shown != _shownBefore;
                if (now - _hiddenAt < HiddenSec) return;
                var pools = (System.Collections.IDictionary)PoolsOf.GetValue(PoolManager.pools);
                foreach (var pair in _hidden) pools[pair.Key] = pair.Value;
                _hidden.Clear();
                return;
            }
            if (now - _hiddenAt < HiddenSec + BroomSec) return;
            _hiddenAt = -1f;
            Check("broom-waits-for-its-notes", !_setOffEarly && BroomSync.Shown > _shownBefore && NetManager.HandlerFaults == _broomFaults,
                $"set off without them: {_setOffEarly}, with them: {BroomSync.Shown > _shownBefore}, errors: {NetManager.HandlerFaults - _broomFaults}");
        }

        private sealed class CountedShot : Projectile
        {
            internal int Ended;
            public override void HandleWallCollision(Collider2D other) => Ended++;
        }

        // Its first jolt rolls at once. It has to shake for this, also where the player has turned that off.
        private void CheckShake()
        {
            float before = CameraController.shakeIntensityMultiplier;
            CameraController.shakeIntensityMultiplier = 1f;
            int shakes = CameraController.shakeCounter, now = shakes;
            bool alone = AttackDice.LeavesDiceAlone(() =>
            {
                CameraController.ShakeCamera(0.1f, true);
                now = CameraController.shakeCounter;
            });
            CameraController.shakeIntensityMultiplier = before;
            Check("shaking-takes-no-dice", alone && now == shakes + 1, $"the dice stayed: {alone}, it shook: {now == shakes + 1}");

            // Nor does a sound, whose pitch is rolled whether it is heard or not.
            bool quiet = AttackDice.LeavesDiceAlone(() => SoundManager.PlayWithDistAndSPR("ChaosWarp", Vector2.zero, 1f));
            Check("sounds-take-no-dice", quiet, $"the dice stayed: {quiet}");
        }

        // A shot that touches two walls in one physics step, as in a corner. The objects are switched off, so only the call counts.
        private void CheckShot()
        {
            var parts = new[] { new GameObject("CheckShot"), new GameObject("CheckWall") };
            foreach (var part in parts) part.SetActive(false);
            var shot = parts[0].AddComponent<CountedShot>();
            var detector = parts[0].AddComponent<ProjectileWallDetector>();
            detector.parentProjectile = shot;
            detector.collisionLayermask = ~0;
            var wall = parts[1].AddComponent<BoxCollider2D>();
            var touch = AccessTools.Method(typeof(ProjectileWallDetector), "OnTriggerEnter2D");
            for (int i = 0; i < 2; i++) touch.Invoke(detector, new object[] { wall });
            Check("shot-ends-once", shot.Ended == 1, $"it touched two walls and ended {shot.Ended} times");
            foreach (var part in parts) Object.Destroy(part);
        }

        private static void CountTry(Player __0) { if (__0 == _dressed) _tries++; }

        private void CheckTries()
        {
            Check("loadout-tries-end", _tries == TriesAllowed, $"{_tries} tries in {LoadoutSeenAt - LoadoutAt:F0}s, {TriesAllowed} are allowed");
            PlayerConfigSync.OnReceived(_loadout);
        }

        private void CheckLoadoutBack() =>
            Check("loadout-works-again", PlayerConfigSync.IsApplied(OtherSlot, Wizard(OtherSlot)), PlayerConfigSync.ConfigOf(Wizard(OtherSlot)).ToString());

        // ---- host ----

        // The game's own fall, only that the place it is sent back to lies over a pit.
        // Into no pit, but as long as in one. The guest hears of it and lets its copy fall.
        private void LetFall()
        {
            _hasFallen = true;
            Player me = Wizard(0);
            me.fall.preFallPos = me.transform.position;
            me.fsm.ChangeState("Fall", true);
        }

        private void WatchFall(float t)
        {
            var wizard = Wizard(0);
            _fell |= wizard.fsm.currentStateName == "Fall";
            if (t < FallAt && !_fell) _stoodAt = wizard.transform.position;
            else _flew = Mathf.Max(_flew, Vector2.Distance(_stoodAt, wizard.transform.position));
        }

        private void FallOverPit()
        {
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(Player), "RequestTeleportMoveToLocation"),
                postfix: new HarmonyMethod(typeof(GuardsProof), nameof(SentTo)));
            Player me = Wizard(0);
            Vector2 over = (Vector2)me.transform.position + 6f * Vector2.up;
            _pit = new GameObject("GuardsPit") { layer = LayerMask.NameToLayer("Pit") };
            _pit.transform.position = over;
            var box = _pit.AddComponent<BoxCollider2D>();
            box.isTrigger = true;
            box.size = new Vector2(4f, 4f);
            bool laid = Physics2D.OverlapPoint(over, ChaosCollisions.layerPit) != null;
            me.fsm.ChangeState("Fall", true);
            bool falls = me.fsm.currentStateName == "Fall";
            _sentTo = null;
            me.RequestTeleportMoveToLocation(over, false);
            bool safe = _sentTo != null && Physics2D.OverlapPoint(_sentTo.Value, ChaosCollisions.layerPit) == null;
            Check("not-back-over-pit", laid && falls && safe, $"pit laid: {laid}, falls: {falls}, asked for {over}, sent to {_sentTo}");
        }

        private static void SentTo(Vector2 __0) => _sentTo = __0;

        private void CheckOutOfPit()
        {
            Object.Destroy(_pit);
            string state = Wizard(0).fsm.currentStateName;
            Check("up-after-fall", state == "Idle", $"state {state}, health {Wizard(0).health.CurrentHealthValue}");
        }

        private void PrepareTrade()
        {
            Player.goldWallet.Deposit(Gold);
            PickupSyncPatch.SendGold(0, Gold);
            FoundRelic.Give(0, PlatinumEater);
        }

        // There is no banker in the hub. The object stays switched off, so only the trade itself runs.
        private void Trade()
        {
            string? dialog = null;
            foreach (string id in DialogManager.dialogDict.Keys)
                if (id.Contains("Banker")) dialog = id;
            if (dialog == null) { Host.Fail("banker-trade", "the game has no dialog of a banker"); return; }
            var place = new GameObject("GuardsBanker");
            place.SetActive(false);
            var banker = place.AddComponent<BankerNpc>();
            banker.player = Wizard(0);
            AccessTools.Field(typeof(Npc), "myDialogID").SetValue(banker, dialog);
            int line = DialogManager.dialogDict[dialog].CurrentIndex, owned = Player.platWallet.balance, gold = Player.goldWallet.balance;
            AccessTools.Method(typeof(BankerNpc), "TradeGold").Invoke(banker, new object[] { false });
            DialogManager.dialogDict[dialog].CurrentIndex = line;
            Object.Destroy(place);
            Check("banker-trade", gold > 0 && Player.goldWallet.balance == 0 && Player.platWallet.balance == owned,
                $"gold left {Player.goldWallet.balance}, platinum {owned} -> {Player.platWallet.balance}: the relic took it");
        }

        // The host does the same with a guest's trade. Afterwards the host's purse, which had no such gold, counts.
        private static void PickUpDuringTrade()
        {
            _leftAfterTrade = -1;
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(NpcOwnershipPatch), "ApplyBankerTrade"),
                prefix: new HarmonyMethod(typeof(GuardsProof), nameof(PickUp)), postfix: new HarmonyMethod(typeof(GuardsProof), nameof(SeeWhatIsLeft)));
        }

        private static void PickUp() => Player.goldWallet.Deposit(PickedUp);
        private static void SeeWhatIsLeft() => _leftAfterTrade = Player.goldWallet.balance;

        // There is no banker in the hub, so the host refuses it.
        private static void AskForRefusedTrade()
        {
            Player.goldWallet.Withdraw(Player.goldWallet.balance); // as TradeGold
            PickupSyncPatch.SendEvent(PickupSyncPatch.KindBanker, (byte)NetManager.OwnSlot, w => BankerTrade.Write(w, BankerPays, Gold, 1));
        }

        private void CheckTrade()
        {
            int paid = GameController.totalPlat - _platinumBefore;
            if (!IsHost)
                Check("trade-takes-what-was-given", _leftAfterTrade == PickedUp, $"{PickedUp} gold came in during the trade, {_leftAfterTrade} left right after it");
            Check("trade-known-here", paid == BankerPays && Player.goldWallet.balance == 0, $"the banker paid {paid}, gold left {Player.goldWallet.balance}");
        }

        // Two that the game stumbles over: without statistics at once, without a prompt when the floor is really loaded.
        private void LoadWithUnfinishedWizard()
        {
            Player unfinished = Wizard(1);
            unfinished.stats = null;
            unfinished.overheadPrompt = null;
            // The guests get these too. From the last floor the map looks for one more, and there is none.
            GameController.tierCount = GameController.MaxTierCount;
            GameController.stageCount = 1;
            string problem = "";
            try { GameController.LoadLevel(Floor); }
            catch (System.Exception e) { problem = e.ToString(); }
            Check("load-begins", problem == "", problem == "" ? "with a wizard without statistics" : problem);
        }

        private bool FloorLoaded(float t)
        {
            bool there = SceneManager.GetActiveScene().name == Floor && !LoadingScreen.loading && !Invariants.ScreenShown
                         && Wizard(0) != null && SessionLoadout.HasStarted(Wizard(0)) && Wizard(1) != null && SessionLoadout.HasStarted(Wizard(1));
            if (!there && t < LoadAt + FloorSec) return false;
            Check("floor-loaded", there, $"in {SceneManager.GetActiveScene().name}, loading: {LoadingScreen.loading}, loading screen seen: {Invariants.ScreenShown}, wizards: {Wizard(0) != null} {Wizard(1) != null}");
            int faults = NetManager.HandlerFaults - _faultsBefore;
            Check("map-failed", faults == 1, $"{faults} errors, one is brought about");
            return true;
        }
    }
}
#endif
