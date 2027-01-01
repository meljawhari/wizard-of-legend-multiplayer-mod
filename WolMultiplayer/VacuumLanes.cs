using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The signature of Vacuum Shot sends seven side by side, and only the first to touch somebody carries him along: at the wall that one bursts,
    // the others just end. Several touch him at once, and which is first the physics of each screen decided: the burst was one lane, 1.5 units,
    // beside the host's (spells-air 2026-12-29_13-29-29, 201.1 s, and other lanes in nearly every run before it).
    // So the host tells which one took hold of him (TargetCaught 0x3D, by the shot's number). A guest's takes hold at once, as it always did, and
    // the host's word moves him to the other. Where the wall is nearer than the word, what the guest saw stays. Whom a shot moves: GrabSync.
    [ModFeature]
    internal static class VacuumLanes
    {
        private const float WaitSec = 1f; // the news can be here before the shot of a friend
        private const int MostWaiting = 32;

        private sealed class Shot
        {
            public VacuumShot It = null!;
            public int Volley; // the frame in which it began to fly
            public readonly List<Entity> Told = new List<Entity>(); // whom the host's holds
        }

        private static readonly List<Shot> _shots = new List<Shot>(); // guest: those that fly
        private static readonly EarlyNews<TargetCaught> _early = new EarlyNews<TargetCaught>(WaitSec, MostWaiting);
        private static readonly AccessTools.FieldRef<VacuumShot, List<Entity>> Holds = AccessTools.FieldRefAccess<VacuumShot, List<Entity>>("hitList");
        private static readonly AccessTools.FieldRef<VacuumShot, bool> AtWall = AccessTools.FieldRefAccess<VacuumShot, bool>("hitWall");

        private static void Init(BepInEx.Configuration.ConfigFile cfg) =>
            Pump.Add(652, "vacuum shots", () => _early.Show(Time.time, Show, word => // the word is heard at 650
                ThrottledLog.Info("vacuum", $"[Vacuum] No shot {word.Thing:X8} of P{word.Caster} here", burst: 5)));

        private static void Patch(Harmony h)
        {
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(VacuumLanes), name);
            GoneThings.Sweep(_shots, shot => shot.It == null);
            h.Patch(AccessTools.DeclaredMethod(typeof(VacuumShot), "Start"), postfix: Own(nameof(Flies)));
            h.Patch(AccessTools.DeclaredMethod(typeof(VacuumShot), "GrabTargetOnContact"), prefix: Own(nameof(Before)), postfix: Own(nameof(After)));
        }

        private static void OnSceneLoaded(string scene) => Clear();
        private static void OnSessionEnd() => Clear();
        private static void ForgetGone() => _shots.RemoveAll(s => s.It == null);

        private static void Clear()
        {
            _shots.Clear();
            _early.Clear();
        }

        private static bool IsGuest => NetManager.IsConnected && !NetManager.IsHost;

        private static void Flies(VacuumShot __instance)
        {
            if (!IsGuest) return;
            ForgetGone();
            // One of a trap or an enemy has no wizard.
            if (TargetCaughtSync.CasterOf(__instance) >= 0) _shots.Add(new Shot { It = __instance, Volley = Time.frameCount });
        }

        private static void Before(List<Entity> ___hitList, out int __state) => __state = ___hitList.Count;

        private static void After(VacuumShot __instance, Entity __0, List<Entity> ___hitList, int __state)
        {
            if (___hitList.Count == __state) return; // it took hold of nobody
            if (IsGuest)
            {
                var mine = _shots.Find(s => ReferenceEquals(s.It, __instance));
                if (mine != null && !mine.Told.Contains(__0) && _shots.Exists(s => s.Volley == mine.Volley && s.Told.Contains(__0))) ___hitList.Remove(__0);
                return;
            }
            if (!NetManager.IsHost) return;
            int caster = TargetCaughtSync.CasterOf(__instance), number = AttackDice.SeedOf(__instance);
            var wizard = __0 as Player;
            var enemy = __0.GetComponent<EnemyNetId>();
            if (caster < 0 || number == 0 || wizard == null && enemy == null) return;
            Vector2 at = __instance.transform.position;
            NetManager.SendMsg(MsgType.TargetCaught, TargetCaughtWire.Write(new TargetCaught
            {
                Caster = (byte)caster, By = Catcher.Vacuum, Target = wizard != null ? (byte)wizard.playerID : TargetCaught.Enemy,
                EnemyId = wizard != null ? (ushort)0 : (ushort)enemy.Id, X = at.x, Y = at.y, Thing = number
            }));
        }

        /// <summary>Guest: the host's shot took hold of somebody.</summary>
        internal static void Hear(TargetCaught word) => _early.Add(word, Time.time);

        private static bool Show(TargetCaught word)
        {
            var shot = _shots.Find(s => s.It != null && AttackDice.SeedOf(s.It) == word.Thing);
            // Over already, or he is: nothing is left to move.
            if (shot == null) return AttackDice.TryFindShot(word.Thing, out _);
            var target = TargetCaughtSync.TargetOf(word);
            if (target == null || AtWall(shot.It)) return true;
            if (!shot.Told.Contains(target)) shot.Told.Add(target);
            int others = 0;
            foreach (var other in _shots)
                if (other != shot && other.Volley == shot.Volley && other.It != null && !other.Told.Contains(target) && Holds(other.It).Remove(target)) others++;
            if (!Holds(shot.It).Contains(target)) Holds(shot.It).Add(target);
            if (others > 0) ThrottledLog.Info("vacuum-lane", $"[Vacuum] P{word.Caster}'s shot {word.Thing:X8} carries {target.name}, not the one beside it", burst: 5);
            return true;
        }
    }
}
