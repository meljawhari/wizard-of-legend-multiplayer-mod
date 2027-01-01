using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The museum of the epilogue shows the run: outfit, arcana and relics of the winner, one other wizard and the time. Each game noted that
    // for itself as the run began and ended, so who joined later, or lost the line and came back, had nothing or something else. Now
    // the host's notes hang on every screen. They go out before the scene, to everybody and to whoever joins there, and in the ending
    // to whoever comes in then: the winner's relic is shown over the wizard that the notes name.
    //
    // They are shown only. The game writes its list of best runs down as the ending is called for, before they are taken over, and
    // forgets them at the title screen.
    [ModFeature]
    internal static class MuseumSync
    {
        private static RunRecord? _record; // guest: of the scene that comes next

        private static void Init(BepInEx.Configuration.ConfigFile cfg) =>
            NetManager.Handle(MsgType.RunRecord, (from, data) => _record = RunRecordWire.Read(data));

        private static void OnSessionEnd() => _record = null;

        /// <summary>Guest, from the call for the ending until it stands: this player joins there, or comes back there, and has not seen how the run ended.
        /// To those who have, the host sends its notes only for the scene after it.</summary>
        internal static bool CameIntoTheEnding => _record != null;

        // -- Host -------------------------------------------------------------------------------------

        /// <summary>Before the guests hear of the scene. In the ending they have been there themselves, and the run is only being closed.</summary>
        internal static void HostLoads(string scene)
        {
            if (scene == EndingSync.EpilogueScene && NetManager.IsConnected) NetManager.SendMsg(MsgType.RunRecord, RunRecordWire.Write(Notes()));
        }

        /// <summary>Before who joins hears of the scene.</summary>
        internal static void SendTo(int connId, string scene)
        {
            if (scene == EndingSync.EndingScene || scene == EndingSync.EpilogueScene)
                NetManager.SendTo(connId, MsgType.RunRecord, RunRecordWire.Write(Notes()), DeliveryMode.ReliableOrdered);
        }

        private static RunRecord Notes()
        {
            var record = new RunRecord { Seconds = GameController.lastTotalTime };
            foreach (var run in RunData.prdDict.Values)
                record.Wizards.Add(new RunRecord.Wizard
                {
                    Slot = (byte)run.playerID, OutfitUpgraded = run.outFitEnhanced, Outfit = run.startOutfit, Relic = run.startItem,
                    Basic = run.startSpellBasic, Dash = run.startSpellDash, Standard = run.startSpellStandard, Signature = run.startSpellSignature,
                    Spare = run.endSpellStock, Arcana = run.endSpellList, Relics = run.endRelicList
                });
            return record;
        }

        // -- Guest ------------------------------------------------------------------------------------

        // Before the scene's own Start, which fills the museum. It looks every id up before it uses one: an arcana or relic that it does not
        // know gets the icon for that, an outfit leaves the statue as it is.
        private static void OnSceneLoaded(string scene)
        {
            if (_record == null || scene != EndingSync.EndingScene && scene != EndingSync.EpilogueScene) return;
            GameController.lastTotalTime = _record.Seconds;
            RunData.prdDict.Clear();
            foreach (var wizard in _record.Wizards)
                RunData.prdDict[wizard.Slot] = new PlayerRunData(null)
                {
                    playerID = wizard.Slot, outFitEnhanced = wizard.OutfitUpgraded,
                    startOutfit = wizard.Outfit, startItem = wizard.Relic,
                    startSpellBasic = wizard.Basic, startSpellDash = wizard.Dash, startSpellStandard = wizard.Standard,
                    startSpellSignature = wizard.Signature, endSpellStock = wizard.Spare,
                    endSpellList = wizard.Arcana, endRelicList = wizard.Relics
                };
            Plugin.Log.LogInfo($"[Ending] the host's notes of the run: {_record.Wizards.Count} wizard(s), {Globals.TimeToString(_record.Seconds)}");
            _record = null;
        }
    }
}
