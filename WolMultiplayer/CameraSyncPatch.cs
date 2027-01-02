using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Per-player camera. The game frames the camera at GetPlayerPositionAverage()
    // (the midpoint of both players). We bias that focus toward the LOCAL player
    // (host→P1, client→P2) so each instance centers on its own wizard.
    //
    //  - Versus and the duel after a boss: Network/VersusView.cs, for the place and the zoom.
    //  - Co-op: fully disjoint — follow the local player only, and disable the
    //    tether/teleport that normally keeps both players on one screen, so each
    //    person can explore independently. While dead: whom the own ghost follows.
    //  - Boss rooms (bosses present): keep vanilla framing (both players + boss are
    //    together anyway), so we don't fight the boss camera.
    [ModFeature]
    internal static class CameraFocus
    {
        internal static bool IsVersus() =>
            GameController.pvpOn || InArena();

        // The versus lobby and arenas; not the duel after a boss, which is part of a co-op run.
        internal static bool InArena() => ActiveScene.Name.Contains("PvP");

        // Co-op: the camera glides to another wizard, but cuts if that one is far away.
        private const float GlideSec = 0.45f;
        private const float GlideMaxDistance = 25f;

        private static Player? _followed;
        private static Vector3 _last, _from;
        private static float _changedAt = -GlideSec;

        // The wizard, or what it made, went with its floor, and nobody asks for it again. Named here it would stay in memory with all that hangs on it.
        private static void ForgetGone()
        {
            if (_followed == null) _followed = null; // Unity's null: a wizard that is gone
        }

        internal static Vector3 Follow(Player wizard, float z)
        {
            Vector3 target = wizard.transform.position;
            target.z = z;
            if (wizard != _followed)
            {
                bool glide = _followed != null && Vector2.Distance(_last, target) <= GlideMaxDistance;
                _followed = wizard;
                _from = _last;
                _changedAt = glide ? Time.unscaledTime : -GlideSec;
            }
            float t = Mathf.SmoothStep(0f, 1f, (Time.unscaledTime - _changedAt) / GlideSec);
            _last = Vector3.Lerp(_from, target, t);
            return _last;
        }
    }

    [HarmonyPatch(typeof(GameController), nameof(GameController.GetPlayerPositionAverage))]
    internal static class CameraFocusPatch
    {
        [HarmonyPostfix]
        static void Postfix(ref Vector3 __result)
        {
            if (!NetManager.SessionActive) return; // not "connected": a host whose last friend has dropped out plays on beside a wizard that waits
            var scripts = GameController.playerScripts;
            if (scripts == null) return;

            if (CameraFocus.IsVersus())
            {
                VersusView.Picture picture = VersusWatch.Look(__result);
                __result = new Vector3(picture.X, picture.Y, __result.z);
                return;
            }

            // Boss rooms: leave vanilla framing. It counts the living only.
            if (GameController.bosses != null && GameController.bosses.Count > 0) return;

            int localId = InputCapture.LocalSlot;
            var local = localId >= 0 && localId < scripts.Length ? scripts[localId] : null;
            if (local == null) return;
            __result = CameraFocus.Follow(Spectate.ShownTo(localId) ?? local, __result.z);
        }
    }

    // Co-op: disable the tether (max-distance movement prevents) and teleport-together
    // so players can explore independently. Versus keeps them (both must stay framed).
    // The camera controller survives scene loads, so the vanilla limits are put back
    // for versus and once the session is over (local couch co-op needs its tether). Not as soon as nobody is
    // connected: the wizard of a friend who may come back stands still, and would hold the host in its place.
    [HarmonyPatch(typeof(CameraController), nameof(CameraController.Update))]
    internal static class CameraUntetherPatch
    {
        private static bool _saved;
        private static bool _untethered;
        private static float _maxHorizontal;
        private static float _maxVertical;
        private static float _teleportRange;

        [HarmonyPrefix]
        static void Prefix(CameraController __instance)
        {
            if (!NetManager.SessionActive || CameraFocus.InArena())
            {
                if (!_untethered) return;
                _untethered = false;
                __instance.maxHorizontalDistBetweenPlayers = _maxHorizontal;
                __instance.maxVerticalDistBetweenPlayers = _maxVertical;
                __instance.teleportToOtherPlayerRange = _teleportRange;
                return;
            }
            if (!_saved)
            {
                _saved = true;
                _maxHorizontal = __instance.maxHorizontalDistBetweenPlayers;
                _maxVertical = __instance.maxVerticalDistBetweenPlayers;
                _teleportRange = __instance.teleportToOtherPlayerRange;
            }
            _untethered = true;
            __instance.maxHorizontalDistBetweenPlayers = float.MaxValue;
            __instance.maxVerticalDistBetweenPlayers = float.MaxValue;
            __instance.teleportToOtherPlayerRange = float.MaxValue;
        }

        // The game zooms out in versus by the distance between wizards 1 and 2, whether they live or not, and not at all if one of them is missing.
        [HarmonyPostfix]
        static void Postfix(CameraController __instance, bool ___overrideCameraUpdate)
        {
            if (!NetManager.SessionActive || ___overrideCameraUpdate) return;
            // Nobody asked for the middle in this frame if nobody lives: the game then leaves the camera where it is.
            if (CameraFocus.IsVersus()) Camera.main.orthographicSize = VersusWatch.Look(__instance.transform.position).Size;
            else Camera.main.orthographicSize = VersusWatch.SizeAfter(Camera.main.orthographicSize);
        }
    }
}
