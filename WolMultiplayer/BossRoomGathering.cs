using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The first wizard over the strip of a boss room calls the others to it. Every screen notices that by
    // itself, a moment apart and maybe with another wizard first, and the game picks the places at random. On a guest
    // the wizards therefore stood at a wrong place until the host's next message, the own one for 0.25 s.
    // Here a guest leaves all where they are and the host moves them; the own one follows its news at once
    // (WizardMoves). The portal that the game shows for each move it makes here would stand at a place where nobody
    // comes to (boss-duel-3p 2026-12-28): a guest shows one where the host's wizard arrives instead. All else stays
    // as it is: the wall, the checkpoint, the intro.
    // A wizard that still flies back from a pit gets a new end of its flight from the game together with the new place. It is given back too:
    // the flight's last step took a friend's wizard to the place that this screen had picked, with the portal there, 4.1 units from the
    // host's, and from there it glided back (ground-aims 2026-12-30_08-17-13, 27.8 s).
    //
    // The ending has a strip like that, but unlike a boss room it does not look whether somebody has crossed it
    // already. Wizards that cross it in the same physics step each started the scene: the bosses appeared and
    // talked two or three times over each other, and one wizard could stay Paused for good.
    //
    // Nobody crosses a strip while the floor still loads. One boss level can follow another, as in a boss rush, and until it is there a guest's copies of the others stand where they
    // stood in the last one: beyond the strip. The boss came at once then and began his intro on the guest two seconds before the host's (attack-meets-4 2026-12-31_15-27-22, 346.2 s).
    // Once the floor is there the strip is switched off and on, so that the engine names who still stands in it.
    [ModFeature]
    internal static class BossRoomGathering
    {
        private static readonly Vector2[] _stood = new Vector2[NetManager.MaxSlots];
        private static readonly Vector2[] _flewTo = new Vector2[NetManager.MaxSlots];
        private static readonly ArrivalPortal[] _portals = new ArrivalPortal[NetManager.MaxSlots];
        private static bool _calling; // guest: in the game's strip, which moves the wizards by itself

        private static void Patch(Harmony h)
        {
            foreach (var room in new[] { typeof(BossRoomEventHandler), typeof(EndingRoomEventHandler) })
                h.Patch(AccessTools.DeclaredMethod(room, nameof(EndingRoomEventHandler.OnTriggerEnter2D)),
                    prefix: new HarmonyMethod(typeof(BossRoomGathering), nameof(MayCross)),
                    postfix: new HarmonyMethod(typeof(BossRoomGathering), nameof(PutBack)),
                    finalizer: new HarmonyMethod(typeof(BossRoomGathering), nameof(Called)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Player), nameof(Player.SpawnAllyPortal)),
                prefix: new HarmonyMethod(typeof(BossRoomGathering), nameof(NotWhileCalling)));
            h.Patch(AccessTools.DeclaredMethod(typeof(EndingRoomEventHandler), nameof(EndingRoomEventHandler.OnTriggerEnter2D)),
                prefix: new HarmonyMethod(typeof(BossRoomGathering), nameof(StartsOnce)));
        }

        // The first to cross it switches the strip off.
        private static bool StartsOnce(Collider2D ___triggerCollider) => ___triggerCollider.enabled;

        private static Collider2D? _strip; // guest: somebody crossed this one while the floor was loading

        private static void Init(BepInEx.Configuration.ConfigFile cfg) => Pump.Add(971, "boss room strip", LookAgain); // after ArriveTogether has let everybody in

        private static void LookAgain()
        {
            if (_strip is null || LoadingScreen.loading) return;
            var strip = _strip;
            _strip = null;
            if (strip == null || !strip.enabled) return; // Unity's null: another floor by now. Off: the room has begun
            strip.enabled = false;
            strip.enabled = true;
        }

        private static void OnSessionEnd()
        {
            _strip = null;
            for (int slot = 0; slot < _portals.Length; slot++) _portals[slot] = default;
            _calling = false;
        }

        private static bool NotWhileCalling() => !_calling;
        private static void Called() => _calling = false;

        /// <summary>Guest: the host has moved this wizard at once, and it arrives there.</summary>
        internal static void HostMoved(int slot, Vector2 at)
        {
            if (slot >= 0 && slot < _portals.Length && _portals[slot].Moved(at.x, at.y, Time.unscaledTime))
                Arrives(at);
        }

        private static void Arrives(Vector2 at)
        {
            Player.SpawnAllyPortal(at, 1f, true);
            for (int slot = 0; slot < _portals.Length; slot++) _portals[slot].AnotherCame(Time.unscaledTime);
        }

        private static bool IsGuest => NetManager.IsConnected && !NetManager.IsHost;

        private static bool MayCross(Collider2D ___triggerCollider)
        {
            if (!IsGuest) return true;
            if (LoadingScreen.loading)
            {
                _strip = ___triggerCollider;
                ThrottledLog.Info("early-crossing", "[Sync] The strip of the boss room is crossed while the floor still loads; it does not count.");
                return false;
            }
            Remember();
            return true;
        }

        private static void Remember()
        {
            foreach (var wizard in GameController.activePlayers)
            {
                _stood[wizard.playerID] = wizard.transform.position;
                _flewTo[wizard.playerID] = wizard.reqTeleLocation;
            }
            _calling = true;
        }

        private static void PutBack()
        {
            if (!IsGuest || !_calling) return;
            _calling = false;
            // Every wizard, not only those this screen would move: the two may differ in who crossed first.
            var there = new System.Collections.Generic.List<Vector2>();
            foreach (var wizard in GameController.activePlayers)
                if (_portals[wizard.playerID].Called(Time.unscaledTime, out float x, out float y)) there.Add(new Vector2(x, y));
            foreach (var at in there) Arrives(at);
            foreach (var wizard in GameController.activePlayers)
            {
                int slot = wizard.playerID;
                wizard.reqTeleLocation = _flewTo[slot];
                if ((Vector2)wizard.transform.position == _stood[slot]) continue;
                Plugin.Log.LogInfo($"[Sync] P{slot} is called into the boss room; the host moves it");
                PlayerStateSync.Place(wizard, _stood[slot]);
            }
        }
    }
}
