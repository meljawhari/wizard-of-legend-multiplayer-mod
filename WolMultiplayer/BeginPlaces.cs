using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Guest: ice and the flight of a wizard begin where the host's did (a fall: OwnFall).
    // Ice: the game only notes it for the wizard's next picture, and until then a dash or a lunge goes on, on each screen for as long as its picture takes. It froze 3.2 units from the
    // host's, with the sound and the ice there (soak-versus-4p 2026-12-30_15-26-47, 1260.1 s). The blow names the place (WizardHit.IceX).
    // Ice does not end a leap. The game carries the wizard on in it to where the leap goes, on the host too (moments-random-versus 2026-12-31_20-05-28, 201.2 s: 3.6 units). So the blow
    // says that as well (IceFlies), and the wizard here stays in its flight. If only the one here flies, its leap ends at the host's place: that one never began, or is over.
    // The pull of a room: the news of the wizard is a message of its own and can come first. It moved the copy along the flight before that had begun here, up to a room away
    // (rooms-air-2+fps120 2026-12-31_17-15-53, 130.8 s: 37.7 units). SurvivalPull names the place (RoomPull.FromX).
    // The way back out of a pit: the same, while the copy still fell. It lies still in its fall, so the news has named that place already.
    [ModFeature]
    internal static class BeginPlaces
    {
        private struct Ice
        {
            public bool Waits, Flies;
            public Vector2 At;
            public int Picture;
        }

        private static readonly Ice[] _ice = new Ice[NetManager.MaxSlots];
        private static readonly Vector2[] _fellAt = new Vector2[NetManager.MaxSlots];
        private static readonly bool[] _fell = new bool[NetManager.MaxSlots]; // on the host, and has not flown back here since

        private static void Init(BepInEx.Configuration.ConfigFile cfg) => Pump.Add(606, "places of falls", Look); // right after "player state"

        private static void Patch(Harmony h)
        {
            h.Patch(AccessTools.DeclaredMethod(typeof(Entity.FrozenState), nameof(Entity.FrozenState.OnEnter)), prefix: new HarmonyMethod(typeof(BeginPlaces), nameof(FreezesThere)));
            h.Patch(AccessTools.Method(typeof(Player), nameof(Player.RequestTeleportMoveToLocation)), prefix: new HarmonyMethod(typeof(BeginPlaces), nameof(FliesFromThere)));
        }

        private static void OnSceneLoaded(string scene) => Clear();

        private static void OnSessionEnd() => Clear();

        private static void Clear()
        {
            System.Array.Clear(_ice, 0, _ice.Length);
            System.Array.Clear(_fell, 0, _fell.Length);
            System.Array.Clear(_fellAt, 0, _fellAt.Length);
        }

        private static bool IsGuest => NetManager.IsConnected && !NetManager.IsHost;

        private static void Look()
        {
            if (!IsGuest) return;
            for (int slot = 0; slot < _fell.Length; slot++)
            {
                if (!PlayerStateSync.HostFalls[slot] || !PlayerStateSync.HasStreamPos[slot]) continue;
                _fell[slot] = true;
                _fellAt[slot] = PlayerStateSync.LastStreamPos[slot];
            }
        }

        /// <summary>Guest: this blow is shown now, and ice comes of it.</summary>
        internal static void IceComes(Player wizard, WizardHit hit) =>
            _ice[wizard.playerID] = new Ice { Waits = true, At = new Vector2(hit.IceX, hit.IceY), Flies = hit.IceFlies, Picture = Time.frameCount };

        /// <summary>The game carries it through the air just now, in whatever state it is.</summary>
        internal static bool Flies(Player wizard) => wizard.throwScript is ThrownItem flight && flight != null && flight.throwInitiated && !flight.throwComplete;

        private static void FreezesThere(Entity ___parent)
        {
            if (!IsGuest || !(___parent is Player wizard) || wizard.playerID < 0 || wizard.playerID >= _ice.Length) return;
            var ice = _ice[wizard.playerID];
            _ice[wizard.playerID] = default(Ice);
            if (ice.Waits && BeginsAt.IsThisIce(ice.Picture, Time.frameCount)) GoThere(wizard, ice.At, "ice", ice.Flies);
        }

        /// <summary>Guest: what begins now began there on the host.</summary>
        internal static void GoThere(Player wizard, Vector2 at, string what, bool hostFlies = false)
        {
            bool own = wizard.playerID == NetManager.OwnSlot;
            float off = Vector2.Distance(wizard.transform.position, at);
            bool flies = Flies(wizard);
            if (!BeginsAt.GoesThere(own, off, PlayerStateSync.LocalSnapThreshold, hostFlies, flies)) return;
            if (flies) WizardFlights.EndAt(wizard.throwScript, at);
            if (own) OwnActionPrediction.GoToHosts(wizard, at);
            else PlayerStateSync.Place(wizard, at);
            if (off > PlayerStateSync.LocalSnapThreshold) ThrottledLog.Info("begins-there", $"[Sync] P{wizard.playerID} was {off:F1} units off as its {what} began, and goes to the host's place first");
        }

        private static void FliesFromThere(Player __instance)
        {
            int slot = __instance.playerID;
            if (!IsGuest || slot < 0 || slot >= _fell.Length || slot == NetManager.OwnSlot || !_fell[slot] || __instance.fsm == null || __instance.fsm.currentStateName != "Fall") return;
            _fell[slot] = false;
            GoThere(__instance, _fellAt[slot], "way back out of a pit");
        }
    }
}
