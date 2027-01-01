using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // A player in the equipment menu (Tab), in a menu of the own room or talking to somebody (shuffler,
    // banker, doctor, ...): the game puts that wizard into its Paused state, where it stands still, its
    // familiars and relic fields do not attack, and portals wait for it. All of these run only on the own
    // screen, so the input says so (AimOptions.InMenu), and the other screens put their copy of the wizard
    // into the same state. A hit ends the state, as in the game.
    [ModFeature]
    internal static class MenuStance
    {
        private const string Paused = "Paused";

        private static readonly bool[] _entered = new bool[NetManager.MaxSlots]; // for the menu that is open now

        // After "remote input" (110), so a wizard is free again for the first input after the menu.
        private static void Init(BepInEx.Configuration.ConfigFile cfg) => Pump.Add(111, "menu stance", () => Follow());

        private static bool _said; // of the own wizard

        private static void OnSessionEnd() => _said = false;

        // Paused by default: the game holds every wizard (cutscene, summary, loading), on each screen by itself.
        internal static bool IsOpen(Player? own) =>
            own != null && own.fsm != null && own.fsm.currentStateName == Paused && own.fsm.defaultStateName != Paused;

        // What the own input says to the other screens, once per frame.
        internal static bool Says(Player? own) => _said = own != null && own.fsm != null
            && MenuWord.Next(_said, own.fsm.currentStateName == Paused, own.fsm.defaultStateName == Paused);

        private static void Follow()
        {
            var wizards = GameController.playerScripts;
            if (wizards == null) return;
            for (int slot = 0; slot < _entered.Length && slot < wizards.Length; slot++)
            {
                bool open = slot != InputCapture.LocalSlot && (NetManager.RemoteInputs[slot].Options & AimOptions.InMenu) != 0;
                if (open == _entered[slot]) continue;
                var fsm = wizards[slot] != null ? wizards[slot].fsm : null;
                string state = fsm != null ? fsm.currentStateName : "";
                if (!open)
                {
                    _entered[slot] = false;
                    // Paused by default: a cutscene or a summary has begun, and that ends by itself.
                    if (state == Paused && fsm!.defaultStateName != Paused) fsm.ChangeState("Idle", false);
                }
                else if (state == "Idle" || state == "Run") // else this copy still finishes something
                {
                    _entered[slot] = true;
                    fsm!.ChangeState(Paused, false);
                }
            }
        }
    }
}
