using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The Chaos Weapons around a wizard go off by themselves when their time is up, also those of a wizard that has fallen meanwhile. The game sends them the way
    // that their wizard moved last, or looked if it stood still. Each screen asked its own body. One that a blow had thrown slides more and more slowly, and
    // comes to rest at another moment on each screen: the host's weapons flew right, and those of two guests left, up to 28 units away
    // (soak-versus-4p 2026-12-29_22-02-09, 830.4 s). A wizard that turns round just then does the same.
    // So the host says from where and which way each one goes (Rebound). A weapon draws back for half a second before it flies, and the word is
    // here by then: nothing waits for it.
    // The same for those that a cast lets go: that cast has the same way everywhere (StepWays), but the weapon goes from where its wizard's body is at that moment. A guest's
    // own wizard is ahead, and a friend's is drawn a little behind: 0.3 to 0.7 units, and up to 3 degrees. On one screen it then met a barrel or the edge of a wall that the
    // host's flew past, and burst up to 12.6 units before it (playthrough-earth 2026-12-30_17-08-13, 729.4 and 913.8 s).
    // Around its wizard a weapon is carried by a speed, and the game never takes that from it as it is let go: it draws back by being put from place to place, and in the one
    // step in which its flight begins, its colliders on already, it slid on by the old speed, 0.1 units in whatever direction it had hovered last. That is another one on
    // each screen. A friend's fire weapon slid into the edge of the arena and burst as it set off, and the host's flew on and burst 1.7 units away
    // (clear-view 2027-01-01_23-10-59, 75.9 s). So in a session it has no speed left once it is let go, on every screen.
    [ModFeature]
    internal static class WeaponsGo
    {
        private static readonly AccessTools.FieldRef<ChaosWeapon, bool> LetGo = AccessTools.FieldRefAccess<ChaosWeapon, bool>("releaseQueued");
        private static readonly AccessTools.FieldRef<ChaosWeapon, bool> Flies = AccessTools.FieldRefAccess<ChaosWeapon, bool>("relCompleted");
        private static readonly AccessTools.FieldRef<ChaosWeapon, Vector2> From = AccessTools.FieldRefAccess<ChaosWeapon, Vector2>("relPos");
        private static readonly AccessTools.FieldRef<ChaosWeapon, Vector2> Way = AccessTools.FieldRefAccess<ChaosWeapon, Vector2>("relVec");
        private static readonly AccessTools.FieldRef<ChaosWeapon, Vector3> TurnsFrom = AccessTools.FieldRefAccess<ChaosWeapon, Vector3>("startRoteVec");
        private static readonly AccessTools.FieldRef<ChaosWeapon, Vector3> TurnsTo = AccessTools.FieldRefAccess<ChaosWeapon, Vector3>("endRoteVec");
        private static readonly System.Reflection.MethodInfo LookLeft = AccessTools.DeclaredMethod(typeof(ChaosWeapon), "SetDirection", new[] { typeof(bool) });

        private static readonly KeptWays _words = new KeptWays(); // guest: the host's went first

        private static void Patch(Harmony h)
        {
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(WeaponsGo), name);
            h.Patch(AccessTools.DeclaredMethod(typeof(ChaosWeapon), "FireWeapon"), postfix: Own(nameof(IsLetGo)));
        }

        private static void OnSceneLoaded(string scene) => _words.Clear();
        private static void OnSessionEnd() => _words.Clear();

        private static void Tell(ChaosWeapon weapon)
        {
            int flight = AttackDice.SeedOf(weapon);
            Vector2 at = From(weapon), way = Way(weapon);
            if (flight != 0 && way != Vector2.zero) NetManager.SendMsg(MsgType.Rebound, ReboundWire.Write(KeptWays.Goes(flight, at.x, at.y, way.x, way.y)));
        }

        private static void IsLetGo(ChaosWeapon __instance)
        {
            if (NetManager.IsConnected) __instance.rigidbody2D.velocity = Vector2.zero;
            if (NetManager.IsConnected && NetManager.IsHost) Tell(__instance);
            else if (_words.Count > 0 && _words.Take(AttackDice.SeedOf(__instance), Time.time, out var word)) GoesAsTheHosts(__instance, word);
        }

        /// <summary>Guest, from ReboundSync: the host's word. False: it is not about a chaos weapon.</summary>
        internal static bool Show(Rebound word)
        {
            if (!AttackDice.TryFindShot(word.Flight, out var shot) || !(shot is ChaosWeapon weapon)) return false;
            if (LetGo(weapon)) GoesAsTheHosts(weapon, word);
            else _words.Keep(word, Time.time); // its time is up in a moment, or the cast that lets it go comes
            return true;
        }

        private static void GoesAsTheHosts(ChaosWeapon weapon, Rebound word)
        {
            if (Flies(weapon))
            {
                ThrottledLog.Info("weapons-go-late", $"[Weapons] one of the host's went from ({word.X:F1}, {word.Y:F1}); here it flies already", burst: 5);
                return;
            }
            KeptWays.ReadWay(word, out float x, out float y);
            From(weapon) = new Vector2(word.X, word.Y);
            Way(weapon) = new Vector2(x, y);
            var turn = Globals.GetRotationVector(new Vector3(x, y, 0f));
            turn.z = KeptWays.TurnsTo(TurnsFrom(weapon).z, turn.z);
            TurnsTo(weapon) = turn;
            LookLeft.Invoke(weapon, new object[] { x < 0f });
        }
    }
}
