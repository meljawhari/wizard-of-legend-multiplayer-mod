#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Diagnostics;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // The game without a session, with the mod in it. One instance plays the same script three times (AloneScript):
    //   first      the patches from the start of the game only, as for a player who never goes online
    //   later      all patches, as for a player who was online before in the same start: the game hosts for a moment at the title screen
    //   without    the mod's patches taken out, and its work in every frame stopped
    // and the first two have to look like the third (AloneSheet), but for the lines and patches that stand there with a reason.
    // Before each the save is as at the start. Still the mod's in the third: room for four wizards in the game's lists (GameController.maxPlayerCount).
    //   alone        one player: title menu, own room, a floor, health, gold, damage both ways, clock, pause, purchase, death, results, save
    //   alone-couch  two players at one computer, the second with a simulated controller: also the join panel, both bars, the shared gold,
    //                falling and getting up
    //   alone-refused  one of the guards that keep the save cannot be laid, as after an update of the game: online play is refused, as host and as
    //                guest, in the picture in which it was begun, with a message, and the save is as before. Then the script, with the guards
    //                in that did go in, against the game without the mod. Without the refusal (SessionLoadout.Tick) the first check fails.
    // A line that is missing, or a fight or purchase that did not come about, fails the run: AloneSheet.Missing.
    // Without the fix: in OwnOutfit.Of leave out the question for a session; then "later" differs or an unlisted patch is named.
    [Scenario("alone", 0)]
    [Scenario("alone-couch", 1)]
    [Scenario("alone-refused", 2)]
    internal sealed class AloneProof : IAutoTestScenario
    {
        private const float PatchSec = 60f, RestSec = 3f;

        private readonly IScenarioHost _host;
        private readonly bool _couch, _refused;
        private readonly StepScript _script;
        private AloneScript? _now;
        private int _takenOut;
        private bool _done, _handsReady;

        public string[] RequiredTags => new string[0];
        public string[] ResidueTags => new string[0];

        public AloneProof(IScenarioHost host, int couch)
        {
            _host = host;
            _couch = couch == 1;
            _refused = couch == 2;
            SyncRecorder.EndFile();
            LayoutWatch.Watching = false; // it looks for things of the mod's own screens
            _script = new StepScript(Lead());
        }

        public void Tick(float now)
        {
            if (_done) return;
            if (_handsReady) SimulatedInput.Tick();
            _now?.Watch();
            try { if (!_script.Run(now)) return; }
            catch (StepScript.Failed e)
            {
                _host.Fail("alone-played", e.Message);
                _now?.BreakOff();
            }
            _done = true;
            InputCapture.ScriptedAlone = false;
            _host.Finish();
        }

        private IEnumerator Lead()
        {
            yield return StepScript.Must(PatchSec, "the title screen", () => AloneScript.AtTitle && Rewired.ReInput.isReady);
            if (_couch)
            {
                SimulatedInput.Start();
                _handsReady = true;
            }
            SaveSandbox.KeepFiles();

            var first = new AloneScript(_host, _couch, "first");
            yield return Pass(first);
            Whole(_host, first, _couch);
            Decide("first-without-a-session", Plugin.PatchedWhere == "", $"the patches of a session came in {(Plugin.PatchedWhere == "" ? "not at all" : Plugin.PatchedWhere)}");

            if (_refused) yield return Refusals();
            else yield return Session();
            var later = new AloneScript(_host, _couch, "later");
            yield return Pass(later);
            Whole(_host, later, _couch);

            _takenOut = ModPatches.TakeOut();
            Pump.KeepOnly(AloneSheet.StagesOfAScript);
            Decide("patches-out", _takenOut > 0 && !ModPatches.Methods().Any(), $"{_takenOut} methods without the mod's patches, {ModPatches.Methods().Count()} still have them");
            var without = new AloneScript(_host, _couch, "without");
            // The title screen that is up was made with the patches.
            GameController.LoadLevel("TitleScreen");
            yield return 1f;
            yield return Pass(without);

            Alike(_host, first, without);
            Alike(_host, later, without);
            foreach (string wrong in AloneSheet.Missing(without.Sheet, _couch)) _host.Fail("without-complete", wrong);
            if (without.Sheet["title.entry-of-the-mod"] == "no" && first.Sheet["title.entry-of-the-mod"] == "yes") _host.Pass("way-online", "the title menu has the mod's entry, the game alone has not");
            else _host.Fail("way-online", $"the mod's entry in the title menu: with it {first.Sheet["title.entry-of-the-mod"]}, without it {without.Sheet["title.entry-of-the-mod"]}");
        }

        private IEnumerator Pass(AloneScript script)
        {
            yield return StepScript.Must(PatchSec, "the title screen", () => AloneScript.AtTitle);
            SaveSandbox.PutBackFiles();
            _now = script;
            yield return script.Play();
            _now = null;
        }

        // As a player who opens a game, sees that nobody comes, and goes back.
        private IEnumerator Session()
        {
            NetManager.StartHost();
            yield return StepScript.Must(PatchSec, "the patches of a session", () => Plugin.PatchedWhere != "");
            yield return RestSec;
            NetManager.Disconnect();
            yield return StepScript.Must(PatchSec, "the end of the session", () => NetManager.State == ConnectionState.Idle && !NetManager.SessionActive);
            yield return RestSec;
        }

        private const string Refusal = "your save could not be protected";
        private static int _refusalsShown;
        private static void NoticeShown(string givenMsg) { if ((givenMsg ?? "").Contains(Refusal)) _refusalsShown++; }

        // The first guards are in, a later one is not: another one for the host than for the guest, whose first session it is then too.
        private IEnumerator Refusals()
        {
            SaveSandbox.PutBackFiles();
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(GameUI), nameof(GameUI.BroadcastNoticeMessage)), postfix: new HarmonyMethod(typeof(AloneProof), nameof(NoticeShown)));
            SessionLoadout.FailsAt = "SetLoadoutEntry";
            yield return Refused("host", () => NetManager.StartHost());
            yield return Refused("host-again", () => NetManager.StartHost());
            yield return Refused("guest-after", () => NetManager.StartClient("127.0.0.1"));
            SessionLoadout.TakeBack();
            SessionLoadout.FailsAt = "UnlockAchievement";
            yield return Refused("guest", () => NetManager.StartClient("127.0.0.1"));
            NetManager.AllowDialing(); // as when all patches are in: a guest then dials in the same call
            yield return Refused("guest-again", () => NetManager.StartClient("127.0.0.1"));
            yield return Refused("host-after", () => NetManager.StartHost());
            F4Patches.UnpatchAll();
        }

        private IEnumerator Refused(string who, Action begins)
        {
            string memory = SaveSandbox.Fingerprint(), disk = SaveSandbox.ReloadFromDisk();
            int shown = _refusalsShown, frame = Time.frameCount;
            begins();
            bool began = NetManager.SessionActive && NetManager.State != ConnectionState.Idle;
            yield return null; // the next picture: this runs before every other stage of the pump
            Decide("refused-" + who, began && NetManager.State == ConnectionState.Idle && Time.frameCount - frame <= 1 && !SessionLoadout.Protected,
                $"began: {began}, {Time.frameCount - frame} pictures later: {NetManager.State}, save protected: {SessionLoadout.Protected}");
            Decide("told-" + who, _refusalsShown == shown + 1, $"the message came {_refusalsShown - shown} times");
            yield return RestSec;
            Decide("stays-out-" + who, NetManager.State == ConnectionState.Idle && !NetManager.SessionActive && !NetManager.IsConnected && AloneScript.AtTitle,
                $"{RestSec} s later: {NetManager.State}, session: {NetManager.SessionActive}, title screen: {AloneScript.AtTitle}");
            Decide("save-as-before-" + who, SaveSandbox.Fingerprint() == memory && SaveSandbox.ReloadFromDisk() == disk, "in memory and on the disk");
        }

        private void Decide(string check, bool good, string detail)
        {
            if (good) _host.Pass(check, detail);
            else _host.Fail(check, detail);
        }

        // Both also for the player who is alone again after a session (roles).
        internal static void Alike(IScenarioHost host, AloneScript with, AloneScript than)
        {
            var differences = AloneSheet.Differences(with.Sheet, than.Sheet);
            host.None(with.Name + "-as-without", differences.Count, with.Sheet.Count, "lines differ" + (differences.Count == 0 ? "" : ": " + string.Join("; ", differences.ToArray())));
        }

        /// <summary>What needs no other sheet, as soon as this one is there: a run that fails later has said it.</summary>
        internal static void Whole(IScenarioHost host, AloneScript with, bool couch)
        {
            string which = with.Name;
            foreach (string wrong in AloneSheet.Missing(with.Sheet, couch)) host.Fail(which + "-complete", wrong);
            List<string>? found = with.Interfered;
            if (found == null) host.Note(which + "-kept-out", "not judged: this build has no marks (tools/PatchMarks)");
            else host.None(which + "-kept-out", found.Count, with.MarksReached, "marks are of patches that changed something without a session and stand in no row of AloneSheet.PatchesOnPurpose"
                + (found.Count == 0 ? "" : ": " + string.Join(", ", found.ToArray())));
        }
    }
}
#endif
