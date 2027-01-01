using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // When somebody takes an exit portal, the host's game gathers and pauses all wizards there and
    // shows them leave before it loads. A portal inside a floor moves all wizards at once, behind a
    // short fade. The host decides when either happens, and guests see the same.
    //
    // ExitPortal: position of the portal that was taken (PortalTaken). A guest's own portal can
    // open a moment later than the host's, so the news waits for it.
    [ModFeature]
    internal static class ExitPortalSync
    {
        private const float SamePlace = 1f;
        private static readonly AccessTools.FieldRef<NextLevelLoader, bool> PortalEntered =
            AccessTools.FieldRefAccess<NextLevelLoader, bool>("portalEntered");

        // Guest: the portal the host's wizards went into, until it is found here.
        private static Vector2 _taken;
        private static readonly PortalNews _news = new PortalNews();

#if DEBUG
        /// <summary>Guest, for the tests: the longest time it looked for the portal that the host went into.</summary>
        internal static float LongestLook;
#endif

        private static void Init(BepInEx.Configuration.ConfigFile cfg)
        {
            NetManager.Handle(MsgType.ExitPortal, (sender, data) =>
            {
                var portal = PortalTaken.Read(data);
                _taken = new Vector2(portal.X, portal.Y);
                _news.Hear(LoadingScreen.loading, Time.unscaledTime);
            });
            Pump.Add(656, "portal taken", () => GuestFollow());
        }

        private static void OnSessionEnd() => _news.Forget();

        private static void Patch(Harmony h)
        {
            // The altar at the end of the ending has a Close of its own, which never calls the portal's.
            foreach (var exit in new[] { typeof(ExitPortal), typeof(EndingAltar) })
                h.Patch(AccessTools.DeclaredMethod(exit, "Close"),
                    postfix: new HarmonyMethod(typeof(ExitPortalSync), "ClosePostfix"));
            h.Patch(AccessTools.Method(typeof(Portal), "OnTriggerEnter2D"),
                prefix: new HarmonyMethod(typeof(ExitPortalSync), "TouchPrefix"),
                postfix: new HarmonyMethod(typeof(ExitPortalSync), "TouchPostfix"));
        }

        private static void ClosePostfix(ExitPortal __instance) => Announce(__instance);

        // The game sets this when a portal inside a floor really starts to move the wizards.
        private static bool Moving =>
            GameController.loadingScreen != null && GameController.loadingScreen.queueDisableOnly;

        private static bool TouchPrefix(out bool __state)
        {
            __state = Moving;
            return !NetManager.IsConnected || NetManager.IsHost;
        }

        private static void TouchPostfix(Portal __instance, bool __state)
        {
            if (__state || !Moving) return;
            // One that has only just opened, under a wizard at the start of the floor as a friend found a shop, opens on guests with the
            // numbers of the run. Those wait for the end of a fade, and this fade has begun: guests saw their wizard fly
            // across the floor, and their screens went dark 0.4 s later (by-hand 2026-12-28_06-30-47, 191.2 s).
            RunNumbersSync.SendNow(true);
            Announce(__instance);
        }

        private static void Announce(Component portal)
        {
            if (!NetManager.IsConnected || !NetManager.IsHost) return;
            Vector2 at = portal.transform.position;
            NetManager.SendMsg(MsgType.ExitPortal, new PortalTaken { X = at.x, Y = at.y }.Write());
#if DEBUG
            AutoTest.CoverageProbe.Hit("feature.ExitPortalSync");
#endif
        }

        private static void GuestFollow()
        {
            float now = Time.unscaledTime;
            var step = _news.Next(LoadingScreen.loading, NetManager.PendingSceneName != null, now);
            if (step == PortalNews.Step.Nothing || step == PortalNews.Step.Wait) return;
            Vector2 at = _taken;
            float waited = _news.Waited(now), looked = _news.Looked(now);
            bool found = step == PortalNews.Step.Look && Enter(at);
            if (!found && step == PortalNews.Step.Look && !_news.GivesUp(now)) return;
            _news.Forget();
#if DEBUG
            if (found) AutoTest.CoverageProbe.Hit("feature.ExitPortalSync");
            LongestLook = Mathf.Max(LongestLook, looked);
#endif
            if (found) Plugin.Log.LogInfo($"[ExitPortal] followed the host at {at} after {waited * 1000f:0} ms");
            else Plugin.Log.LogWarning($"[ExitPortal] did not follow the host at {at}, loading={LoadingScreen.loading}");
        }

        private static bool Enter(Vector2 at)
        {
            foreach (var portal in UnityEngine.Object.FindObjectsOfType<ExitPortal>())
            {
                if (Vector2.Distance(portal.transform.position, at) > SamePlace) continue;
                // As in NextLevelLoader.Update, which never sees a button press on a guest.
                foreach (var wizard in GameController.activePlayers)
                {
                    PlayerStateSync.Place(wizard, portal.transform.position);
                    wizard.fall.ignoreFall.AddMod(new BoolVarStatMod("LevelLoad", true, 0));
                    wizard.hurtBoxObj.SetActive(false);
                }
                var loader = portal.GetComponentInChildren<NextLevelLoader>();
                if (loader != null)
                {
                    loader.CurrentOverheadPrompt = null;
                    PortalEntered(loader) = true;
                }
                portal.Deactivate();
                portal.Close();
                return true;
            }
            foreach (var portal in UnityEngine.Object.FindObjectsOfType<Portal>())
            {
                if (Vector2.Distance(portal.transform.position, at) > SamePlace) continue;
                portal.StartCoroutine("TeleportPlayer");
                return Moving; // not while a wizard is still busy
            }
            return false;
        }
    }
}
