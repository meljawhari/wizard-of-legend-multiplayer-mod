using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // A mimic that waits as a chest shakes now and then, which gives it away. When it does, each screen rolled for itself, and how often it looks
    // at all is rolled as the mimic is made: the shakes came up to 1.5 s apart (rooms-earth-1 2026-12-28_01-35-12, 79 to 98 s). So only the host's
    // mimic shakes by itself, and guests are told.
    [ModFeature]
    internal static class MimicShake
    {
        private static readonly AccessTools.FieldRef<MimicEnemy, int> Clock = AccessTools.FieldRefAccess<MimicEnemy, int>("shakeStopwatchID");

        // A mimic that has struck and sees nobody any more shuts and shakes in one frame. Its shake is told at once, its state goes with the stream, some 50 ms later: the copy still struck when it
        // was told, and then lay still for up to 3 s (memory-floors 2026-12-29_23-53-19, 155.0 and 158.5 s). So the word waits for the copy to shut.
        private const float WaitsSec = 1f;
        private const string Picture = "Shake";

        // A large mimic shakes the first time it looks around, right after it was made: its number comes after that, and the guests do not have it yet. That shake was lost, and theirs lay still for up to
        // 2.5 s (rooms-ice-1 2026-12-31_23-51-39, 222.9 s). So the host says it as soon as the mimic has its number, and a guest keeps the word until the mimic is there. If that took longer than a
        // shake is worth (WaitsSec), it only comes to lie as the host's does after it.
        private const float KeepsSec = 3f; // by then the host's has shaken again
        private static readonly List<MimicEnemy> _untold = new List<MimicEnemy>(); // host
        private static readonly List<int> _come = new List<int>();
        private static readonly Dictionary<int, float> _waits = new Dictionary<int, float>(); // guest: by the mimic's id, when its word came

        private static void Init(BepInEx.Configuration.ConfigFile cfg) => Pump.Add(652, "first shakes of mimics", Tick); // "message handlers" is 650

        private static void Tick()
        {
            if (!NetManager.IsConnected) return;
            if (NetManager.IsHost) TellTheFirst();
            else if (_waits.Count > 0) ShowTheFirst();
        }

        private static void TellTheFirst()
        {
            for (int i = _untold.Count - 1; i >= 0; i--)
            {
                var mimic = _untold[i];
                if (mimic == null || mimic.anim == null || mimic.fsm == null || !(mimic.fsm.currentState is MimicEnemy.MimicIdleState))
                {
                    _untold.RemoveAt(i);
                    continue;
                }
                if (!(EnemyStateSync.IdOf(mimic.fsm) is EnemyNetId { Id: >= 0 } id)) continue;
                _untold.RemoveAt(i);
                var picture = mimic.anim.GetCurrentAnimatorStateInfo(0);
                if (!picture.IsName(Picture)) continue;
                Tell(id.Id, Mathf.Clamp01(picture.normalizedTime));
#if DEBUG
                FirstTold++;
#endif
            }
        }

        private static void ShowTheFirst()
        {
            _come.Clear();
            foreach (var word in _waits)
                if (Time.time - word.Value > KeepsSec || EnemyStateSync.EntityOf(word.Key) is MimicEnemy it && it != null && it.anim != null && it.fsm?.currentState is MimicEnemy.MimicIdleState) _come.Add(word.Key);
            foreach (int id in _come)
            {
                float late = Time.time - _waits[id];
                _waits.Remove(id);
                if (late <= KeepsSec) Shake((MimicEnemy)EnemyStateSync.EntityOf(id)!, late <= WaitsSec ? 0f : 1f);
            }
        }

        private static void Tell(int id, float through) =>
            NetManager.SendMsg(MsgType.ShotPlace, ShotPlaceWire.Write(new ShotPlace { What = ShotEvent.MimicShakes, By = ShotPlace.Boss, Enemy = (ushort)id, X = through }));

        private static void Patch(Harmony h)
        {
            h.Patch(AccessTools.DeclaredMethod(typeof(MimicEnemy.MimicIdleState), "HandleTargetAcquisition"),
                prefix: new HarmonyMethod(typeof(MimicShake), nameof(Looks)), postfix: new HarmonyMethod(typeof(MimicShake), nameof(Looked)));
            h.Patch(AccessTools.DeclaredMethod(typeof(MimicEnemy.MimicIdleState), "OnEnter"), postfix: new HarmonyMethod(typeof(MimicShake), nameof(Shuts)));
        }

        private static void OnSessionEnd()
        {
            _waits.Clear();
            _untold.Clear();
            _come.Clear();
        }

        private static void Shuts(MimicEnemy ___parent)
        {
            if (_waits.Count == 0 || !(EnemyStateSync.PuppetOf(___parent) is EnemyNetId id) || !_waits.TryGetValue(id.Id, out float came)) return;
            _waits.Remove(id.Id);
            if (Time.time - came <= WaitsSec) Shake(___parent, 0f);
        }

#if DEBUG
        internal static int FirstTold; // host, for chest-sync
        internal static int Shown, ByItself; // guest, for chest-sync: when the host's did, and when this screen rolled
#endif

        // A guest's mimic finds nobody by itself: what it does about a wizard is the host's too.
        private static bool Looks(MimicEnemy ___parent, ref bool __result, out int __state)
        {
            __state = Clock(___parent);
            if (EnemyStateSync.PuppetOf(___parent) == null) return true;
            __result = false;
            return false;
        }

        private static void Looked(MimicEnemy ___parent, int __state)
        {
#if DEBUG
            if (Clock(___parent) != __state && EnemyStateSync.PuppetOf(___parent) != null) ByItself++;
#endif
            if (!NetManager.IsHost || Clock(___parent) == __state) return;
            if (EnemyStateSync.IdOf(___parent.fsm) is EnemyNetId { Id: >= 0 } id) Tell(id.Id, 0f);
            else _untold.Add(___parent);
        }

        /// <summary>
        /// Host: a guest that has just taken over the run hears which mimics are in the middle of a shake. Its copies lay still until the next one, for as long as the world stood in a pause
        /// (pause-alone-floor 2026-12-31_00-23-14).
        /// </summary>
        internal static void TellOfRunning(int slot)
        {
            foreach (var pair in EnemyStateSync.SnapshotIds())
            {
                if (!(pair.Value is MimicEnemy mimic) || mimic == null || mimic.anim == null || !mimic.gameObject.activeInHierarchy || !(mimic.fsm?.currentState is MimicEnemy.MimicIdleState)) continue;
                var picture = mimic.anim.GetCurrentAnimatorStateInfo(0);
                if (!picture.IsName(Picture) || picture.normalizedTime >= 1f) continue;
                NetManager.SendToSlot(slot, MsgType.ShotPlace, ShotPlaceWire.Write(new ShotPlace
                    { What = ShotEvent.MimicShakes, By = ShotPlace.Boss, Enemy = (ushort)pair.Key, X = picture.normalizedTime }));
            }
        }

        /// <summary>Guest: the host's shakes now.</summary>
        /// <param name="through">So much of the shake is over, from 0 to 1.</param>
        internal static void Show(int mimic, float through)
        {
            var there = EnemyStateSync.EntityOf(mimic);
            if (there != null && !(there is MimicEnemy)) return;
            if (there is MimicEnemy it && it.anim != null && it.fsm?.currentState is MimicEnemy.MimicIdleState) Shake(it, Mathf.Clamp01(through));
            else _waits[mimic] = Time.time;
        }

        private static void Shake(MimicEnemy it, float through)
        {
            it.anim.Play(Picture, -1, through);
#if DEBUG
            Shown++;
#endif
        }
    }
}
