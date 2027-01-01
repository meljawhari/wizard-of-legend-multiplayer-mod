#if DEBUG
using System.Collections;
using HarmonyLib;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // last-guard   Limited Guard on the guest's wizard, worn down to its last blow. As its two seconds end on the host another blow lands, so that it goes on there. In the
    //              game that is a matter of one frame; here the host strikes in that frame, and the guest's seconds are a little shorter, so that they end first.
    //   goes-on       the host's guard outlasted its fifth blow; without that the run shows nothing
    //   stays-there   a second later, when the guest's own two seconds are long over, it is still there on the guest's screen
    //   goes-there    it goes there when the host's goes
    // Co-op only: in versus the relic does nothing (LimitedGuard.OnTakeDamageEnterPlus ends at once while GameController.pvpOn).
    //
    // Without the fix (LastGuard.StaysAsOnHost: "return true;"): stays-there fails.
    [Scenario("last-guard")]
    internal sealed class LastGuardProof : SweepSession, IAutoTestScenario
    {
        private const string Room = "IceBossLevel", Has = "has", Gone = "gone";
        private const float LimitSec = 30f, ApartSec = 2.4f, LookSec = 1f, GoneSec = 4f, GuestsSec = 1.6f; // the blows: two seconds, and what one is late on the guest
        private static readonly AccessTools.FieldRef<LimitedGuard, int> Left = AccessTools.FieldRefAccess<LimitedGuard, int>("guardCount");
        private static readonly AccessTools.FieldRef<LimitedGuard, ChaosQuickStopwatch> Lasts = AccessTools.FieldRefAccess<LimitedGuard, ChaosQuickStopwatch>("activeStopwatch");
        private static bool _strikesAgain;

        public LastGuardProof(IScenarioHost test) : base(test, false)
        {
            if (!test.IsHostRole) return;
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(AccessTools.Inner(typeof(LimitedGuard), "<StartTimers>c__Iterator0"), "MoveNext"),
                prefix: new HarmonyMethod(typeof(LastGuardProof), nameof(AsItEnds)));
        }

        private static LimitedGuard? Guard => Wizard(Guest).inventory.itemDict.TryGetValue(LimitedGuard.staticID, out Item relic) ? (LimitedGuard)relic : null;

        private static void Strike() => Wizard(Guest).health.TakeDamage(new AttackInfo { skillID = "LastGuardTest", damage = 1 });

        private static bool Begun(object steps) => (int)AccessTools.Field(steps.GetType(), "$PC").GetValue(steps) > 0; // its first step starts the two seconds

        // Before the relic looks whether its time is over.
        private static void AsItEnds(object __instance)
        {
            var guard = Guard;
            if (!_strikesAgain || !Begun(__instance) || guard == null || Left(guard) > 0 || Lasts(guard).IsRunning) return;
            _strikesAgain = false;
            Strike();
        }

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            yield return Load(Room);
            yield return Until("wizards-free", LimitSec, () => IsFree(Wizard(0)) && IsFree(Wizard(Guest)));
            Wizard(Guest).inventory.AddItem(LimitedGuard.staticID, false, true);
            Order("arm", Has);
            yield return Until("guest-has-it", LimitSec, () => GuestSays() == Has);

            _strikesAgain = true;
            while (Guard != null && Left(Guard) > 0)
            {
                Strike();
                if (Left(Guard) > 0) yield return Wait(ApartSec);
            }
            yield return Within(ApartSec, () => !_strikesAgain);
            yield return Wait(LookSec);
            Check("goes-on", Guard != null && Left(Guard) < 0, Guard == null ? "it is gone" : $"{Left(Guard)} blows left");
            Order("go", "look");
            yield return Within(LimitSec, () => GuestSays() != "");
            Check("stays-there", GuestSays() == Has && Guard != null, $"the guest says \"{GuestSays()}\", the host {(Guard != null ? Has : Gone)}");
            yield return Within(LimitSec, () => Guard == null);
            Order("go", Gone);
            yield return Within(GoneSec + 1f, () => GuestSays() != "");
            Check("goes-there", GuestSays() == Gone && Guard == null, $"the guest says \"{GuestSays()}\"");
            yield return Wait(LookSec);
        }

        private void Check(string name, bool good, string detail)
        {
            if (good) Test.Pass(name, detail);
            else Test.Fail(name, detail);
        }

        protected override void Judge(bool isHost) { } // the host asks the guest on the way

        private float _askedAt;
        private bool _shorter;

        protected override void Obey(string[] order, bool isNew, float now)
        {
            if (Test.IsHostRole || Wizard(Guest) == null) return;
            if (isNew) _askedAt = now;
            var guard = Guard;
            bool has = guard != null;
            if (guard != null && order[1] == "arm" && !_shorter)
            {
                _shorter = true;
                Diagnostics.SyncRecorder.StepApart("the guard's two seconds are shorter on the guest");
                Lasts(guard).SetDelay(GuestsSec, false, false);
            }
            if (order[2] == Gone)
            {
                if (!has || now - _askedAt > GoneSec) Answer(order, has ? Has : Gone);
            }
            else if (order[1] == "arm") Answer(order, has ? Has : "");
            else if (isNew) Answer(order, has ? Has : Gone);
        }
    }
}
#endif
