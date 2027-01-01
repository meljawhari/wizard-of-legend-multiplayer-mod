using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The earth waves of an earth mage, and those of the earth boss's strongest leap, look for the nearest wizard at every step. Each screen
    // did so by its own picture: with two wizards about equally near, the guest's wave went for one and the host's for the other.
    // So the host says whom each wave hunts and from which step on, only when that changes. A guest's wave is a little behind the
    // host's, so the word is mostly here in time; until it comes the wave chooses by itself. The way there follows the host's in WaveWays.
    // No other wave of the game chooses anew.
    [ModFeature]
    internal static class EarthWaves
    {
        private sealed class Hunt
        {
            public EarthWave It = null!;
            public ushort Enemy;
            public byte State, Number; // the number of the enemy's state, and which wave of it
            public readonly HuntStory Story = new HuntStory();
        }

        private static readonly List<Hunt> _hunts = new List<Hunt>();
        private static readonly EarlyNews<ShotTarget> _early = new EarlyNews<ShotTarget>();
        private static readonly List<EarthWave> _made = new List<EarthWave>(); // by the attack that makes waves right now
        private static bool _making;

        private static readonly AccessTools.FieldRef<Wave, Transform?> Target = AccessTools.FieldRefAccess<Wave, Transform?>("targetTrans");
        private static readonly AccessTools.FieldRef<Wave, TargetInfo?> Found = AccessTools.FieldRefAccess<Wave, TargetInfo?>("targetInfo");
        private static readonly AccessTools.FieldRef<Wave, int> Step = AccessTools.FieldRefAccess<Wave, int>("wavesElapsed");

        private static void Patch(Harmony h)
        {
            GoneThings.Sweep(_hunts, hunt => hunt.It == null);
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(EarthWaves), name);
            h.Patch(AccessTools.DeclaredMethod(typeof(EarthWave), "Awake"), postfix: Own(nameof(Made)));
            foreach (var make in new[]
                     {
                         AccessTools.DeclaredMethod(typeof(EarthMage.EarthMageEarthWaveState), "CreateWave"),
                         AccessTools.DeclaredMethod(typeof(EarthBoss.EarthBossLeapAttackState), "CreateEarthWaves")
                     })
                h.Patch(make, prefix: Own(nameof(Begin)), finalizer: Own(nameof(End)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Wave), "GetHomingVector"), prefix: Own(nameof(Chooses)), postfix: Own(nameof(HasChosen)));
        }

        private static void OnSceneLoaded(string scene) => Forget();
        private static void OnSessionEnd() => Forget();

        private static void Forget()
        {
            _hunts.Clear();
            _early.Clear();
        }

        private static void Begin()
        {
            _made.Clear();
            _making = NetManager.IsConnected;
        }

        private static void Made(EarthWave __instance)
        {
            if (_making) _made.Add(__instance);
        }

        private static void End(Enemy.SkillState __instance)
        {
            _making = false;
            if (_made.Count == 0) return;
            if (EnemyStateSync.StateNumber(__instance.parent.fsm, out int id, out byte state)) Follow(id, state);
            _made.Clear(); // or the last waves, and whom they hunted, would stay in memory after their floor
        }

        private static void Follow(int id, byte state)
        {
            _hunts.RemoveAll(hunt => hunt.It == null || !hunt.It.gameObject.activeInHierarchy);
            for (int i = 0; i < _made.Count; i++)
                _hunts.Add(new Hunt { It = _made[i], Enemy = (ushort)id, State = state, Number = (byte)i });
            _early.Show(Time.time, Hear);
        }

        private static Hunt? Of(Wave it)
        {
            foreach (var hunt in _hunts)
                if (ReferenceEquals(hunt.It, it)) return hunt;
            return null;
        }

        /// <summary>Which wave of its attack this is, or -1.</summary>
        internal static int NumberOf(Wave it) => Of(it)?.Number ?? -1;

        /// <summary>Guest: the host's word.</summary>
        internal static void Show(ShotTarget word)
        {
            _early.Add(word, Time.time);
            _early.Show(Time.time, Hear);
        }

        private static bool Hear(ShotTarget word)
        {
            var hunt = _hunts.Find(one => one.Enemy == word.EnemyId && one.State == word.Index && one.Number == word.Caster);
            hunt?.Story.Hear(word.Round, word.Target);
            return hunt != null;
        }

        private static void Chooses(Wave __instance, out bool __state)
        {
            __state = false;
            if (!NetManager.IsConnected || NetManager.IsHost || !__instance.autoTarget) return;
            if (!(Of(__instance) is Hunt hunt) || !hunt.Story.At(Step(__instance), out byte slot) || slot == ShotTarget.Enemy) return;
            var wizard = slot == ShotTarget.Nobody ? null : GameController.playerScripts[slot];
            if (wizard == null && slot != ShotTarget.Nobody) return;
            Target(__instance) = wizard != null ? wizard.transform : null; // nobody: it goes straight, as the host's does
            __instance.autoTarget = false; // for this step
            __state = true;
        }

        private static void HasChosen(Wave __instance, bool __state)
        {
            if (__state) __instance.autoTarget = true;
            if (!NetManager.IsConnected || !NetManager.IsHost || !__instance.autoTarget) return;
            if (!(Of(__instance) is Hunt hunt)) return;
            var found = Found(__instance) as TargetInfo;
            // Nobody in reach: it goes on to the last one, and so does the guest's. One that never had one says so, or the guest's picks its own.
            if (found == null && hunt.Story.At(int.MaxValue, out _)) return;
            // A decoy or a helper: there each screen's wave chooses by itself.
            byte target = found == null ? ShotTarget.Nobody : found.entity is Player wizard ? (byte)wizard.playerID : ShotTarget.Enemy;
            int step = Step(__instance);
            if (hunt.Story.Goes(step, target))
                NetManager.SendMsg(MsgType.ShotTarget, ShotTargetWire.Write(new ShotTarget
                {
                    Caster = hunt.Number, Kind = ShotTarget.WaveHunts, Index = hunt.State, Round = (byte)step, Target = target, EnemyId = hunt.Enemy
                }));
        }
    }
}
