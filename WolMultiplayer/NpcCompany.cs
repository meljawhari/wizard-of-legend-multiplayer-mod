using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // People turn to whoever walks up to them, and the face in the mirror comes and goes with whoever stands before it. On each screen only
    // the own wizard can speak to them (NpcOwnershipPatch), so they also looked only at that one: a friend spoke to a merchant's back, or to
    // an empty mirror. The other wizards' places are known here, so nobody has to tell anything.
    // With several beside them they look at the one of the lowest slot, which is the same one on every screen whoever was there first. Only
    // whoever speaks to them is always looked at on the own screen.
    [ModFeature]
    internal static class NpcCompany
    {
        private const float WhoeverTalks = 99999f; // Npc.FacePlayer: no place is given
        private const float Slack = 3f; // beyond Npc.maxPlayerRange: gone without having walked out, as somebody who is put elsewhere

        private struct Visit
        {
            public Npc Npc;
            public Player Wizard;
        }

        private static readonly List<Visit> _visits = new List<Visit>(); // also of the own wizard, and without a session: one may begin meanwhile

        private static MirrorNpc? _mirror; // whose face was shown last

        private static readonly AccessTools.FieldRef<Npc, bool> TurnsToPlayer = AccessTools.FieldRefAccess<Npc, bool>("autoFacePlayer");
        private static readonly AccessTools.FieldRef<Npc, bool> IgnoresEnemies = AccessTools.FieldRefAccess<Npc, bool>("ignoreEnemiesInRange");
        private static readonly AccessTools.FieldRef<Npc, float> EnemyRange = AccessTools.FieldRefAccess<Npc, float>("enemyDetectionRange");
        private static readonly AccessTools.FieldRef<MirrorNpc, bool> FaceShown = AccessTools.FieldRefAccess<MirrorNpc, bool>("faceVisible");
        private static readonly System.Reflection.MethodInfo ToggleFace = AccessTools.Method(typeof(MirrorNpc), "ToggleFace");

        private static void Init(BepInEx.Configuration.ConfigFile cfg) => Pump.Add(117, "npc company", () => Tick()); // after RoomKeepers

        private static void Patch(Harmony h)
        {
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(NpcCompany), name);
            // Postfixes run for the others' wizards too, whom NpcTriggerPrefix keeps out.
            h.Patch(AccessTools.Method(typeof(Npc), "OnTriggerStay2D"), postfix: Own(nameof(StandsThere)));
            h.Patch(AccessTools.Method(typeof(Npc), "OnTriggerExit2D"), postfix: Own(nameof(WalksOff)));
            h.Patch(AccessTools.Method(typeof(Npc), "FacePlayer"), prefix: Own(nameof(FacePrefix)));
            h.Patch(ToggleFace, prefix: Own(nameof(TogglePrefix)));
        }

        private static Player? WizardOf(Collider2D touch) =>
            touch.gameObject.name == "AllyFloorContact" && touch.transform.parent != null ? touch.transform.parent.GetComponent<Player>() : null;

        private static void StandsThere(Npc __instance, Collider2D __0)
        {
            var wizard = WizardOf(__0);
            if (wizard == null || IndexOf(__instance, wizard) >= 0) return;
            _visits.Add(new Visit { Npc = __instance, Wizard = wizard });
        }

        private static void WalksOff(Npc __instance, Collider2D __0)
        {
            var wizard = WizardOf(__0);
            int at = wizard == null ? -1 : IndexOf(__instance, wizard);
            if (at >= 0) _visits.RemoveAt(at);
        }

        private static int IndexOf(Npc npc, Player wizard)
        {
            for (int i = 0; i < _visits.Count; i++)
                if (_visits[i].Npc == npc && _visits[i].Wizard == wizard) return i;
            return -1;
        }

        private static bool IsOver(Visit visit)
        {
            if (visit.Npc == null || visit.Wizard == null || !visit.Wizard.gameObject.activeInHierarchy) return true;
            float range = visit.Npc.maxPlayerRange;
            return range < float.MaxValue && Vector2.Distance(visit.Npc.transform.position, visit.Wizard.transform.position) > range + Slack;
        }

        private static void Tick()
        {
            for (int i = _visits.Count - 1; i >= 0; i--)
                if (IsOver(_visits[i])) _visits.RemoveAt(i);
            if (!NetManager.SessionActive) return;
            for (int i = 0; i < _visits.Count; i++)
            {
                var npc = _visits[i].Npc;
                if (npc is MirrorNpc mirror)
                {
                    if (!FaceShown(mirror)) ToggleFace.Invoke(mirror, new object[] { true });
                }
                else if (npc.player == null && TurnsToPlayer(npc) && npc.isActiveAndEnabled && !EnemiesNear(npc)) npc.FacePlayer(WhoeverTalks);
            }
            // Its last visitor has left the game, or was put elsewhere.
            if (_mirror != null && FaceShown(_mirror) && !Wanted(_mirror)) ToggleFace.Invoke(_mirror, new object[] { false });
        }

        // Then nobody can speak to them, as in Npc.OnTriggerStay2D.
        private static bool EnemiesNear(Npc npc)
        {
            if (IgnoresEnemies(npc)) return false;
            Vector2 here = npc.transform.position;
            for (int i = 0; i < GameController.enemies.Count; i++)
            {
                var enemy = GameController.enemies[i];
                if (enemy != null && Vector2.Distance(enemy.transform.position, here) <= EnemyRange(npc)) return true;
            }
            return false;
        }

        // The wizard whom somebody looks at.
        private static Player? LookedAt(Npc npc)
        {
            if (npc.player != null && DialogManager.dialogInProgress && DialogManager.currentDialogID == npc.myDialogID) return npc.player;
            Player? first = npc.player;
            for (int i = 0; i < _visits.Count; i++)
                if (_visits[i].Npc == npc && _visits[i].Wizard != null && (first == null || _visits[i].Wizard.playerID < first.playerID)) first = _visits[i].Wizard;
            return first;
        }

        // A place that is given stays: some of the museum look at something there.
        private static bool FacePrefix(Npc __instance, ref float __0)
        {
            if (!NetManager.SessionActive || __0 != WhoeverTalks) return true;
            var wizard = LookedAt(__instance);
            if (wizard == null) return false;
            __0 = wizard.transform.position.x;
            return true;
        }

        // The own wizard leaves, or a shot flies out: the face stays for whoever is still there.
        private static bool TogglePrefix(MirrorNpc __instance, bool __0)
        {
            if (__0) _mirror = __instance;
            return __0 || !NetManager.SessionActive || !Wanted(__instance);
        }

        // The wizard, or what it made, went with its floor, and nobody asks for it again. Named here it would stay in memory with all that hangs on it.
        private static void ForgetGone()
        {
            if (_mirror == null) _mirror = null; // Unity's null: a mirror that is gone
        }

        private static bool Wanted(MirrorNpc mirror)
        {
            if (RoomKeepers.FriendsSpeakToMirror) return true;
            for (int i = 0; i < _visits.Count; i++)
                if (_visits[i].Npc == mirror) return true;
            return false;
        }

        /// <summary>It speaks to a friend whose wizard may still be on its way here on this screen.</summary>
        internal static void SpeaksAlready(MirrorNpc mirror)
        {
            _mirror = mirror;
            FaceShown(mirror) = true;
        }
    }
}
