#if DEBUG
using System.Collections.Generic;
using System.Text;
using HarmonyLib;
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // save-isolation: two players with different saves play together and each keeps their own.
    // One instance starts from the "advanced" profile, the other from "fresh"; run it both ways
    // round (-SaveProfiles "advanced,fresh" and "fresh,advanced").
    //
    //   hub    every wizard on both screens has its owner's solo loadout; the guest then changes
    //          outfit and basic arcana the way the hub menus do, and both screens follow
    //   level  Ice and back, so the game saves on LoadLevel and wizards are built anew
    //   end    the save on disk: entry 0 is the own loadout, the other entries never changed,
    //          no unlock or platinum came over from the other player
    //   own    each wizard picks up a signature arcana that is new to both saves: only its owner has
    //          it afterwards, and the list of best runs shows the own wizard;
    //          the other's cursed relics earn nothing here, and the stored loadouts are the solo ones
    [Scenario("save-isolation")]
    internal sealed class SaveIsolationProof : IAutoTestScenario
    {
        private enum Phase { Connect, Hub, AwaitGo, Edit, LeaveHub, Level, LeaveLevel, HubAgain, Pickup, End }

        private const string Level = "Ice";
        private const float ConnectRetrySec = 5f;
        private const float PhaseTimeoutSec = 90f;
        private const float BootTimeoutSec = 210f;
        private const float HostLingerSec = 5f;
        private const string EditedBasic = "AirSpinBasic";

        private static readonly string[] DefaultSkills = { "WindSlashBasic", "Dash", "ShootFireArc", "ShootFireball" };

        private sealed class Loadout
        {
            public string Outfit = "", Relic = "";
            public string[] Skills = new string[0];
            public const int Signature = 3;          // in both profiles

            // As ShownBy describes a wizard.
            public string OnWizard => $"{Outfit}|{string.Join(",", Skills)}!,,|{Relic}";
            // As SaveSandbox describes a save entry.
            public string InSave => $"{Outfit}|{string.Join(",", Skills)},,|{Signature}|{Relic}";
        }

        private readonly IScenarioHost _host;
        private readonly F4HostBootstrapper _boot;
        private readonly Loadout[] _wanted = new Loadout[2];
        private HubRendezvous _guestReady = new HubRendezvous(1);
        private bool _guestSignals;
        private Phase _phase = Phase.Connect;
        private float _phaseStart = -1f;
        private float _nextRetry;
        private string _before = "", _hub = "";
        private int _gift;
        private readonly string[] _new = new string[2]; // by slot

        public string[] RequiredTags => new string[0];
        public string[] ResidueTags => new string[0];

        public SaveIsolationProof(IScenarioHost host)
        {
            _host = host;
            _boot = new F4HostBootstrapper(host, "host-bootstrap");
            InputCapture.SetScriptedProvider(() =>
            {
                var state = new InputState();
                if (_guestSignals) _guestReady.Beat(state);
                return state;
            });
        }

        private int Own => _host.IsHostRole ? 0 : 1;
        private static bool Advanced => SaveSandbox.Profile == "advanced";

        public void Tick(float now)
        {
            if (_phaseStart < 0f)
            {
                if (!Begin(now)) { Enter(Phase.End, now); _host.Finish(); return; }
            }
            float elapsed = now - _phaseStart;
            switch (_phase)
            {
                case Phase.Connect: TickConnect(now); break;
                case Phase.Hub: TickHub(now); break;
                case Phase.AwaitGo:
                    if (NetManager.PendingDriveGo)
                    {
                        NetManager.ConsumeDriveGo();
                        StartEdit(now);
                    }
                    else if (elapsed > PhaseTimeoutSec)
                    {
                        _host.Fail("host-go", "the host never saw the solo loadouts");
                        Stop();
                    }
                    break;
                case Phase.Edit:
                    if (!Shown("edit-shown", elapsed)) break;
                    _guestSignals = !_host.IsHostRole;
                    Enter(Phase.LeaveHub, now);
                    break;
                case Phase.LeaveHub: TickLeave(now, Level, Phase.Level); break;
                case Phase.Level:
                    if (!Shown("level-loadouts", elapsed)) break;
                    _guestSignals = !_host.IsHostRole;
                    Enter(Phase.LeaveLevel, now);
                    break;
                case Phase.LeaveLevel: TickLeave(now, ScenarioGates.HubScene, Phase.HubAgain); break;
                case Phase.HubAgain:
                    if (!_boot.PumpRejoin(now)) { Stop(); break; }
                    if (!Shown("hub-again-loadouts", elapsed)) break;
                    CheckSave();
                    CheckBestRun();
                    CheckCursed();
                    CheckPresets();
                    ChooseNewArcana();
                    _guestSignals = !_host.IsHostRole;
                    Enter(Phase.Pickup, now);
                    break;
                case Phase.Pickup: TickPickup(now, elapsed); break;
                case Phase.End:
                    // The host stays until the guest is done, or the guest would lose its session.
                    if (elapsed > (_host.IsHostRole ? HostLingerSec : 0f)) Stop();
                    break;
            }
        }

        private bool Begin(float now)
        {
            _phaseStart = now;
            string profile = SaveSandbox.Profile;
            if (profile != "advanced" && profile != "fresh")
            {
                _host.Fail("profiles", $"needs -SaveProfiles \"advanced,fresh\" or \"fresh,advanced\", got {profile}");
                return false;
            }
            _wanted[Own] = Solo(Advanced);
            _wanted[1 - Own] = Solo(!Advanced);
            _before = SaveSandbox.Fingerprint();
            Log("start", _before);
            if (_host.IsHostRole) NetManager.StartHost();
            else NetManager.StartClient(Plugin.HostIP.Value);
            return true;
        }

        private static Loadout Solo(bool advanced) => new Loadout
        {
            Outfit = advanced ? SaveSandbox.AdvancedOutfits[0] : "Hope",
            Skills = (string[])(advanced ? SaveSandbox.AdvancedSkills[0] : DefaultSkills).Clone(),
            Relic = advanced ? SaveSandbox.AdvancedRelic : Globals.startingItemID,
        };

        private void Enter(Phase phase, float now)
        {
            _phase = phase;
            _phaseStart = now;
        }

        private void Stop()
        {
            _phase = Phase.End;
            _guestSignals = false;
            _host.Finish();
        }

        private void TickConnect(float now)
        {
            if (!_host.IsHostRole && NetManager.State == ConnectionState.Idle && now >= _nextRetry)
            {
                _nextRetry = now + ConnectRetrySec;
                NetManager.StartClient(Plugin.HostIP.Value);
            }
            if (_host.IsHostRole ? NetManager.PeerSlotCount >= 1 : NetManager.IsConnected && NetManager.OwnSlot == 1)
            {
                _host.Pass("joined", $"slot {NetManager.OwnSlot}, profile {SaveSandbox.Profile}");
                Enter(Phase.Hub, now);
            }
            else if (now - _phaseStart > BootTimeoutSec)
            {
                _host.Fail("joined", $"no connection within {BootTimeoutSec}s");
                Stop();
            }
        }

        private void TickHub(float now)
        {
            // A new player's title screen starts the tutorial; this test wants the hub.
            var data = GameDataManager.gameData;
            bool cleared = data.tutorialCleared;
            data.tutorialCleared = true;
            var boot = _boot.Pump(now);
            data.tutorialCleared = cleared;
            if (boot == F4HostBootstrapper.Status.Failed) { Stop(); return; }

            if (!Shown("solo-loadouts", now - _phaseStart)) return;
            string scene = SceneManager.GetActiveScene().name;
            if (scene != ScenarioGates.HubScene)
            {
                _host.Fail("hub", $"both players should be in {ScenarioGates.HubScene}, this one is in {scene}");
                _phase = Phase.End;
                return;
            }
            var room = SceneThings.One<PlayerRoom>();
            _gift = Traverse.Create(room).Field("oneTimePlatinumGift").GetValue<int>();
            GameDataManager.Save(true, true);
            _hub = SaveSandbox.ReloadFromDisk();
            Log("hub", _hub);

            // The guest may change its loadout only after the host has checked the old one.
            if (!_host.IsHostRole) { Enter(Phase.AwaitGo, now); return; }
            NetManager.SendMsg(MsgType.DriveGo, new byte[0]);
            StartEdit(now);
        }

        private void StartEdit(float now)
        {
            var guest = _wanted[1];
            // Either way an outfit the guest owns, and for "advanced" the couch partner's.
            guest.Outfit = guest.Outfit == "Hope" ? "Patience" : SaveSandbox.AdvancedOutfits[1];
            guest.Skills[0] = EditedBasic;
            if (!_host.IsHostRole)
            {
                var me = GameController.playerScripts[1];
                bool equipped = me.EquipOutfit(guest.Outfit);
                me.AssignSkillSlot(0, EditedBasic, false, false);
                GameDataManager.Save(true, true);
                _host.Note("guest-edit", $"outfit {guest.Outfit} (accepted={equipped}), basic {EditedBasic}");
            }
            Enter(Phase.Edit, now);
        }

        private void TickLeave(float now, string scene, Phase next)
        {
            if (_host.IsHostRole)
            {
                var ready = _guestReady.Poll(_host, now - _phaseStart);
                if (ready == Gate.Failed) { _phase = Phase.End; return; }
                if (ready != Gate.Open) return;
                GameController.LoadLevel(scene);
            }
            else if (SceneManager.GetActiveScene().name != scene)
            {
                if (now - _phaseStart <= PhaseTimeoutSec) return;
                _host.Fail("scene-" + scene, $"still in {SceneManager.GetActiveScene().name}");
                Stop();
                return;
            }
            _guestSignals = false;
            _guestReady = new HubRendezvous(1);
            _expectedScene = scene;
            Enter(next, now);
        }

        private string _expectedScene = ScenarioGates.HubScene;

        // True once both wizards here have the loadouts they should have.
        private bool Shown(string check, float elapsed)
        {
            string wrong = "";
            if (SceneManager.GetActiveScene().name != _expectedScene || LoadingScreen.loading) wrong = "not in " + _expectedScene;
            for (int slot = 0; slot < 2 && wrong.Length == 0; slot++)
            {
                var players = GameController.playerScripts;
                var wizard = players != null && slot < players.Length ? players[slot] : null;
                string shown = SessionLoadout.HasStarted(wizard) ? ShownBy(wizard!) : "no wizard";
                if (shown != _wanted[slot].OnWizard) wrong = $"slot {slot} has {shown}, expected {_wanted[slot].OnWizard}";
            }
            if (wrong.Length == 0)
            {
                _host.Pass(check, $"{_wanted[0].OnWizard} and {_wanted[1].OnWizard}");
                return true;
            }
            if (elapsed > (_phase == Phase.Hub ? BootTimeoutSec : PhaseTimeoutSec))
            {
                _host.Fail(check, wrong);
                Stop();
            }
            return false;
        }

        private static string ShownBy(Player p)
        {
            var text = new StringBuilder(p.outfitID).Append('|');
            for (int i = 0; i < p.assignedSkills.Length; i++)
            {
                if (i > 0) text.Append(',');
                var skill = p.assignedSkills[i];
                if (skill != null) text.Append(skill.skillID).Append(skill.isSignature ? "!" : "");
            }
            text.Append('|').Append(p.designatedItemID);
            if (!p.inventory.ContainsItem(p.designatedItemID)) text.Append(" (not in inventory)");
            return text.ToString();
        }

        private void CheckSave()
        {
            GameDataManager.Save(true, true);
            string end = SaveSandbox.ReloadFromDisk();
            Log("end", end);
            var before = Fields(_before);
            var hub = Fields(_hub);
            var after = Fields(end);

            Check("own-entry", after["p0"] == _wanted[Own].InSave, $"{after["p0"]}, expected {_wanted[Own].InSave}");
            Check("p1-untouched", after["p1"] == before["p1"], $"{before["p1"]} -> {after["p1"]}");
            Check("file-shape", !after.ContainsKey("p2"), "the file has the game's own two loadouts, though the game had four in memory");
            foreach (string set in new[] { "skills", "signatures", "outfits", "items", "npcs" })
                Check(set + "-unchanged", after[set] == hub[set], $"{hub[set]} -> {after[set]}");
            string platinum = (Advanced ? SaveSandbox.AdvancedPlatinum : _gift).ToString();
            Check("platinum", after["platinum"] == platinum, $"{after["platinum"]}, expected {platinum}");
            Check("tutorial-flag", after["tutorialCleared"] == "1", "set by the hub, as in solo play");
            if (!Advanced) CheckNothingCameOver();
        }

        // As after a run. The game takes the co-op "winner", which is the host if nobody leads.
        private void CheckBestRun()
        {
            RunHistoryEntry.Save();
            var best = GameDataManager.gameVars.GetRunEntries()[0]; // the list of normal runs
            string outfit = best == null ? "no entry" : best.outfitID;
            Check("best-run-own-wizard", outfit == _wanted[Own].Outfit, $"{outfit}, expected {_wanted[Own].Outfit}");
        }

        // The Steam achievement for four cursed relics looks at every active wizard. They are put into the
        // bag for this one question, without their effects.
        private void CheckCursed()
        {
            var cursed = new List<Item>();
            foreach (Item item in LootManager.completeItemDict.Values)
                if (item.isCursed && cursed.Count < 4) cursed.Add(item);
            bool others = FourCursed(1 - Own, cursed), own = FourCursed(Own, cursed);
            Check("cursed-relics-own-wizard", cursed.Count == 4 && own && !others,
                $"{cursed.Count} cursed relics; earned by the own wizard: {own}, by the other: {others}");
        }

        private static bool FourCursed(int slot, List<Item> cursed)
        {
            var bag = GameController.playerScripts[slot].inventory.itemDict;
            for (int i = 0; i < cursed.Count; i++) bag["AutoTestCursed" + i] = cursed[i];
            try { return (bool)AccessTools.Method(typeof(AchievementManager), "HoldingFourCursed").Invoke(null, null); }
            finally { for (int i = 0; i < cursed.Count; i++) bag.Remove("AutoTestCursed" + i); }
        }

        // The stored loadouts: whatever its slot, a player reads and writes the solo set, never the couch partner's.
        private void CheckPresets()
        {
            const int Place = 5;
            var saved = GameDataManager.gameVars;
            LoadoutEntry[] read = saved.GetLoadouts(Own);
            var solo = (LoadoutEntry[])AccessTools.Field(typeof(GameVars), "p1Loadouts").GetValue(saved);
            var partner = (LoadoutEntry[])AccessTools.Field(typeof(GameVars), "p2Loadouts").GetValue(saved);
            LoadoutEntry soloBefore = solo[Place], partnerBefore = partner[Place];
            var entry = (LoadoutEntry)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(LoadoutEntry));
            saved.SetLoadoutEntry(entry, Place, Own);
            bool written = ReferenceEquals(solo[Place], entry), foreign = !ReferenceEquals(partner[Place], partnerBefore);
            solo[Place] = soloBefore;
            partner[Place] = partnerBefore;
            Check("presets-own-set", ReferenceEquals(read, solo) && written && !foreign,
                $"slot {Own} reads the solo set: {ReferenceEquals(read, solo)}, writes it: {written}, writes the partner's: {foreign}");
        }

        // The same two on both screens: the profiles differ only in the arcana of the advanced one.
        private void ChooseNewArcana()
        {
            var ids = new List<string>();
            foreach (var skill in GameController.playerScripts[Own].skillsDict.Values)
                if (skill != null && skill.hasSignatureVariant && !skill.isUnlocked && !skill.isBasic && !skill.isDash
                    && System.Array.IndexOf(SaveSandbox.AdvancedSkills[0], skill.skillID) < 0
                    && System.Array.IndexOf(SaveSandbox.AdvancedSkills[1], skill.skillID) < 0) ids.Add(skill.skillID);
            ids.Sort(System.StringComparer.Ordinal);
            for (int slot = 0; slot < _new.Length; slot++) _new[slot] = ids[slot];
        }

        private void TickPickup(float now, float elapsed)
        {
            if (_host.IsHostRole)
            {
                var ready = _guestReady.Poll(_host, elapsed);
                if (ready == Gate.Failed) { _phase = Phase.End; return; }
                if (ready != Gate.Open) return;
                for (int slot = 0; slot < _new.Length; slot++)
                    GameController.playerScripts[slot].PickUpSkill(_new[slot], true, false); // relayed to the guest
            }
            else if (!GameController.playerScripts[0].HasSkill(_new[0]) || !GameController.playerScripts[1].HasSkill(_new[1]))
            {
                if (elapsed <= PhaseTimeoutSec) return;
                _host.Fail("pickup-shown", $"{_new[0]} and {_new[1]} never arrived");
                Stop();
                return;
            }
            GameDataManager.Save(true, false);
            var saved = GameDataManager.gameData.skillDataDictionary;
            for (int slot = 0; slot < _new.Length; slot++)
            {
                bool has = saved.TryGetValue(_new[slot], out var arcana) && (arcana.isUnlocked || arcana.signatureUnlocked);
                Check(slot == Own ? "own-pickup-unlocked" : "others-pickup-not-unlocked", has == (slot == Own),
                    $"{_new[slot]} of slot {slot}, unlocked here: {has}");
            }
            Log("pickup", SaveSandbox.ReloadFromDisk());
            _guestSignals = false;
            Enter(Phase.End, now);
        }

        // Only the fresh save can show it: the advanced one has these itself.
        private void CheckNothingCameOver()
        {
            var data = GameDataManager.gameData;
            var found = new List<string>();
            foreach (string id in SaveSandbox.AdvancedSkills[0])
                if (data.skillDataDictionary.TryGetValue(id, out var skill) && skill.isUnlocked) found.Add(id);
            foreach (string id in SaveSandbox.AdvancedOutfits)
                if (data.outfitDataDictionary.TryGetValue(id, out bool unlocked) && unlocked) found.Add(id);
            if (data.CheckItemDataEntry(SaveSandbox.AdvancedRelic)) found.Add(SaveSandbox.AdvancedRelic);
            Check("no-foreign-unlocks", found.Count == 0, found.Count == 0 ? "none" : string.Join(",", found.ToArray()));
        }

        private static Dictionary<string, string> Fields(string line)
        {
            var fields = new Dictionary<string, string>();
            foreach (string part in line.Split(' '))
            {
                int at = part.IndexOf('=');
                if (at > 0) fields[part.Substring(0, at)] = part.Substring(at + 1);
            }
            return fields;
        }

        private void Check(string name, bool ok, string detail)
        {
            if (ok) _host.Pass(name, detail);
            else _host.Fail(name, detail);
        }

        private static void Log(string phase, string line) =>
            Plugin.Log.LogInfo($"[AUTOTEST-SAVE] phase={phase} {line}");
    }
}
#endif
