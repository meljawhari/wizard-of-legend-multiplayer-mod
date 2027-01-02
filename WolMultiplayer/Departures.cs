using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Host: a guest left or lost the connection. For "Rejoin Time" seconds their place stays
    // reserved (NetManager knows them by session token) and in co-op their wizard waits: it stands
    // still, cannot be hurt and is ignored by enemies. After that it is removed, here and, through
    // the player stream, on the other screens. In versus the wizard is out at once, so leaving
    // never saves anyone and never holds up a round. Who says goodbye is not waited for at all.
    [ModFeature]
    internal static class Departures
    {
        private const byte GraceSetting = 8;
        private const string DeadState = "Dead";

        private static readonly bool[] _away = new bool[NetManager.MaxSlots];
        private static readonly bool[] _kept = new bool[NetManager.MaxSlots]; // the others were told that the place is kept
        private static readonly bool[] _sheltered = new bool[NetManager.MaxSlots]; // is here, but its game stands still
        private static readonly float[] _awayUntil = new float[NetManager.MaxSlots]; // unscaled time

        private static readonly List<Player> _waiting = new List<Player>(); // scratch, used every frame

        internal static bool IsAway(int slot) => _away[slot];

        /// <summary>Host: somebody lost the connection and the wizard is still here. NetManager.IsConnected is false then if nobody else is connected.</summary>
        internal static bool AnyWaiting
        {
            get
            {
                for (int slot = 1; slot < _away.Length; slot++)
                    if (_away[slot] && WizardOf(slot) != null) return true;
                return false;
            }
        }

        // After peer events were raised, so nothing of a departed player reaches the next frame.
        private static void Init(BepInEx.Configuration.ConfigFile cfg) => Pump.Add(725, "away wizards", () => Tick());

        private static void OnSessionEnd()
        {
            Array.Clear(_away, 0, _away.Length);
            Array.Clear(_sheltered, 0, _sheltered.Length);
        }

        private static void OnPeerLeft(int slot)
        {
            // In the menu there is nothing to come back to, and who left on purpose does not come
            // back: the place is free for anybody.
            bool goodbye = NetManager.LeftOnPurpose(slot);
            string scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
            int grace = goodbye || scene == "TitleScreen" || scene == "InitialLoad" ? 0 : Settings.GetInt(GraceSetting);
            _away[slot] = true;
            _sheltered[slot] = false;
            _awayUntil[slot] = Time.unscaledTime + grace;
            NetManager.LetGoOfInput(slot);
            PickupSyncPatch.DropHeld(slot);
            VersusRound.Leave(slot);
            if (CameraFocus.InArena() && !VersusRound.Over) RemoveWizard(slot);
            if (grace > 0) Plugin.Log.LogInfo($"[Away] Slot {slot} left; its place is kept for {grace}s");
            _kept[slot] = grace > 0;
            PlayerNotices.Tell(goodbye ? PlayerNews.Left : PlayerNews.LostConnection, slot, grace);
        }

        private static void OnPeerJoined(int slot)
        {
            NpcOwnershipPatch.AnswerAgain(slot, isBack: _away[slot]);
            if (!_away[slot])
            {
                RunData.prdDict?.Remove(slot); // a newcomer: what the run noted of whoever had this place before is not theirs (served by the tailor, first outfit)
                return;
            }
            _away[slot] = false;
            Player? wizard = WizardOf(slot);
            if (wizard != null) Wake(wizard);
            PlayerNotices.Tell(PlayerNews.Returned, slot);
            Plugin.Log.LogInfo($"[Away] Slot {slot} is back (wizard {(wizard != null ? "kept" : "to be spawned")})");
        }

        private static void Tick()
        {
            bool versus = CameraFocus.InArena();
            for (int slot = 1; slot < NetManager.MaxSlots; slot++)
            {
                if (!_away[slot]) { ShelterStanding(slot, versus); continue; }
                Player? wizard = WizardOf(slot);
                if (wizard != null)
                {
                    // The end of a round still needs its winner; the arena reset then removes it.
                    if (versus && VersusRound.Over) continue;
                    if (versus) RemoveWizard(slot);
                    else Shelter(wizard);
                }
                if (Time.unscaledTime >= _awayUntil[slot] && !LoadingScreen.loading) GiveUp(slot);
            }
            if (!versus) EndRunWithoutAway();
        }

        // Nobody can dodge while their game stands still. Not in versus or in the duel after a boss: there it would save whoever holds the window.
        private static void ShelterStanding(int slot, bool versus)
        {
            bool still = StandingStill.Of(slot) && !versus && !GameController.pvpOn;
            if (!still && !_sheltered[slot]) return;
            _sheltered[slot] = still;
            Player? wizard = WizardOf(slot);
            if (wizard == null) return;
            if (still) Shelter(wizard);
            else Wake(wizard);
        }

#if DEBUG
        /// <summary>For tests: whoever is away here is not waited for any longer.</summary>
        internal static void EndWait(int slot) => _awayUntil[slot] = 0f;
#endif

        private static void GiveUp(int slot)
        {
            if (!NetManager.ReleaseReservation(slot)) return; // just came back, OnPeerJoined follows
            _away[slot] = false;
            RemoveWizard(slot);
            if (_kept[slot]) PlayerNotices.Tell(PlayerNews.GivenUp, slot); // while the name is known
            PlayerConfigSync.Forget(slot);
            VersusRound.PlaceFreed(slot);
            RandomBuildSync.Forget(slot);
            Plugin.Log.LogInfo($"[Away] Slot {slot} did not come back; its place is free");
            PlayerNotices.Tell(PlayerNews.PlaceFree, slot); // on every screen
        }

        private static Player? WizardOf(int slot)
        {
            Player[] all = GameController.playerScripts;
            return all != null && slot < all.Length && all[slot] != null ? all[slot] : null;
        }

        private static bool IsDead(Player wizard) => wizard.fsm != null && wizard.fsm.currentStateName == DeadState;

        // Every frame: level loads, falls and cutscenes undo parts of it.
        private static void Shelter(Player wizard)
        {
            if (IsDead(wizard) || wizard.health == null) return;
            wizard.health.invulnerable = true;
            GameController.allies.Remove(wizard.gameObject);  // whom enemies aim at
            GameController.players.Remove(wizard.gameObject); // whom bosses wait for
        }

        private static void Wake(Player wizard)
        {
            if (IsDead(wizard) || wizard.health == null) return;
            wizard.health.invulnerable = false;
            wizard.RegisterPlayer();
        }

        // The game ends a run when the last wizard dies. If only waiting ones are left alive,
        // nobody is there to play on. Deaths in the duel after a boss do not count.
        private static void EndRunWithoutAway()
        {
            Player[] all = GameController.playerScripts;
            if (all == null || GameController.pvpOn || Array.IndexOf(_away, true) < 0 || LoadingScreen.loading) return;
            if (OnlyWaitingOnesLive(all))
                foreach (Player wizard in _waiting)
                {
                    wizard.health.invulnerable = false;
                    wizard.fsm.ChangeState(DeadState);
                    Plugin.Log.LogInfo($"[Away] Everyone present is dead; slot {wizard.playerID} falls with them");
                }
            _waiting.Clear(); // or it would name the wizard of an earlier floor
        }

        private static bool OnlyWaitingOnesLive(Player[] all)
        {
            bool anyoneHere = false;
            for (int slot = 0; slot < all.Length; slot++)
            {
                Player wizard = all[slot];
                if (wizard == null || wizard.fsm == null) continue;
                bool dead = IsDead(wizard);
                if (_away[slot]) { if (!dead) _waiting.Add(wizard); continue; }
                if (!dead || wizard.inventory.GetResurrectItem() != null) return false;
                anyoneHere = true;
            }
            return anyoneHere;
        }

        // Either role. As GameController.LoadLevel does it; Player.OnDestroy leaves the other lists.
        internal static void RemoveWizard(int slot)
        {
            Player? wizard = WizardOf(slot);
            if (wizard == null) return;
            GameController.allies.Remove(wizard.gameObject);
            LeftLit.GoesOutWith(wizard);
            UnityEngine.Object.DestroyImmediate(wizard.gameObject);
            GameController.playerScripts[slot] = null;
            FloorLootSync.ForgetWizard(slot);
            Player.UpdateActivePlayers();
            // The game's own rule after a level load. On the host it lets slot 1 be filled again.
            if (slot == 1 && NetManager.IsHost) GameController.p2Joined = false;
            Plugin.Log.LogInfo($"[Away] Removed the wizard of slot {slot}");
        }
    }

    // The hub's exits open for the pair of slots 0 and 1. Online they open for whoever is here:
    // also for a host who is alone, and for slots 0 and 2.
    [HarmonyPatch(typeof(PlayerRoom), nameof(PlayerRoom.Update))]
    internal static class HubExitPatch
    {
        [HarmonyPrefix]
        private static void Prefix(out bool __state)
        {
            __state = GameController.p2Joined;
            if (NetManager.IsHost && GameController.p1Joined) GameController.p2Joined = EveryoneSpawned();
        }

        [HarmonyFinalizer]
        private static void Finalizer(bool __state) => GameController.p2Joined = __state;

        internal static bool EveryoneSpawned()
        {
            Player[] all = GameController.playerScripts;
            for (int slot = 1; slot < all.Length && slot < NetManager.MaxSlots; slot++)
                if (all[slot] == null && NetManager.IsSlotConnected(slot)) return false;
            return true;
        }
    }

    // The door of the versus lobby: a fight needs somebody else.
    [HarmonyPatch(typeof(PvpStageLoader), nameof(PvpStageLoader.Update))]
    internal static class VersusDoorPatch
    {
        [HarmonyPrefix]
        private static void Prefix(out bool __state)
        {
            __state = GameController.p2Joined;
            if (NetManager.IsHost && GameController.p1Joined)
                GameController.p2Joined = NetManager.IsConnected && HubExitPatch.EveryoneSpawned();
        }

        [HarmonyFinalizer]
        private static void Finalizer(bool __state) => GameController.p2Joined = __state;
    }
}
