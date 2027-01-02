using HarmonyLib;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The relic SuperCritChance rolls at each critical blow of its wizard: a hit makes the blow much stronger, and the time stands almost still for a fifth of a second, for the whole game, as it
    // does with two on one couch. The host decides about blows, so only its time stood still (moments-random 2026-12-31_20-12-31, 155.6 s). And a guest's own copy of a blow, of which only spark and
    // sound count, announces a critical hit of its own dice (Attack.ExecuteAttack): the relic could roll there and hold that guest's time alone.
    // So a guest never rolls, and the host's stop comes with the number of that blow (HitNumbersWire). The other stops of the game: signatures (SignatureSlowMo), parries (WizardHitSync), and the
    // ends of wizards, bosses and rounds, which each screen shows with the end itself.
    [ModFeature]
    internal static class CritStops
    {
        private const float Sec = 0.2f, Pace = 0.01f; // SuperCritChance.OnCritEvent
        private static bool _stopped; // host: in this frame

        private static void Patch(Harmony h) => h.Patch(AccessTools.DeclaredMethod(typeof(SuperCritChance), nameof(SuperCritChance.OnCritEvent)),
            prefix: new HarmonyMethod(typeof(CritStops), nameof(MayRoll)), postfix: new HarmonyMethod(typeof(CritStops), nameof(Rolled)));

        private static bool MayRoll(AttackInfo __0, out int __state)
        {
            __state = __0.damage;
            return !NetManager.SessionActive || NetManager.IsHost;
        }

        private static void Rolled(AttackInfo __0, int __state)
        {
            if (__0.damage != __state && NetManager.SessionActive && NetManager.IsHost) _stopped = true;
        }

        /// <summary>Host: whether the time was held in this frame. Asked once in each.</summary>
        internal static bool TakeStop()
        {
            bool stopped = _stopped;
            _stopped = false;
            return stopped;
        }

        /// <summary>Guest: the host's time was held.</summary>
        internal static void Show()
        {
            if (!TimeScaleController.paused && !PauseSync.WorldPaused) TimeScaleController.SetTimeScaleDelayOverRealTime(Sec, Pace, true, true);
        }

        private static void OnSessionEnd() => _stopped = false;
    }
}
