#if DEBUG
using System;
using System.Collections;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // boss-last-blow   the boss falls, and a moment later all wizards: the host has won the room, so every screen has. Co-op only, as boss rooms are.
    //   moment      on the guest's screen the wizards lay there before the boss did; its news of the death is held for DeathLate, as after a lost packet
    //   won-there   title and confetti came there once, as on the host
    //   exit-there  so did what follows them: fanfare, chest and exit
    //   crossed-while-loading  before all that: while the floor still loads the host's wizard touches the strip of the boss room on the guest's screen, as its copy did that stood there in the
    //               level before. Nothing begins on the guest until the host's wizard goes in, and then it does. Without the fix (BossRoomGathering.MayCross: leave out the part with
    //               LoadingScreen.loading): the boss is there already
    //
    // Without the fix (BossForms.IsWon: always "lying != wizards"): won-there and exit-there fail.
    [Scenario("boss-last-blow")]
    internal sealed class BossLastBlowProof : SweepSession, IAutoTestScenario
    {
        private const string Room = "AirBossLevel", Watch = "watch", Won = "won", Exit = "exit", Ready = "ready";
        private const float LimitSec = 30f, WonSec = 5f, ExitSec = 8f, BlowEverySec = 0.25f, DeathLate = 0.6f;

        private static int _titles;
        private BossRoomEventHandler? _room;
        private bool _wizardsFirst;
        private bool _crosses, _crossed; // guest: it is to touch the strip while the floor loads; it did
        private int _heldId; // guest: of the boss whose fall is held back; -1: it has fallen here

        public BossLastBlowProof(IScenarioHost test) : base(test, false)
        {
            _titles = 0;
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(StageTitleUI), "AnnounceVictory"), postfix: new HarmonyMethod(typeof(BossLastBlowProof), nameof(TitleShown)));
        }

        private static void TitleShown() => _titles++;

        private bool Flag(string name) => _room != null && (bool)AccessTools.Field(typeof(BossRoomEventHandler), name).GetValue(_room);
        private Boss? TheBoss => _room == null ? null : AccessTools.Field(typeof(BossRoomEventHandler), "boss").GetValue(_room) as Boss;
        private static bool AllLie => new[] { 0, Guest }.All(slot => Wizard(slot) != null && Wizard(slot).IsDead);

        // -- Host ------------------------------------------------------------------------------

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            Order("early", Watch);
            yield return Until("guest-crosses", LimitSec, () => GuestSays() == Ready);
            yield return Load(Room);
            yield return Until("wizards-free", LimitSec, () => IsFree(Wizard(0)) && IsFree(Wizard(Guest)));
            _room = SceneThings.One<BossRoomEventHandler>();
            yield return Wait(1f); // the boss comes at once if he comes
            Order("early", Won);
            yield return Within(LimitSec, () => GuestSays() != "");
            Check("crossed-while-loading", GuestSays() == "crossed, waits", $"the guest says \"{GuestSays()}\"");
            HostPlaces.PutQuietly(Wizard(0), _room.GetComponent<Collider2D>().bounds.center);
            yield return Until("boss-fights", LimitSec, () => Flag("bossSpawned"));
            Order("arm", Watch);
            yield return Until("guest-watches", LimitSec, () => GuestSays() == Ready);

            Boss boss = TheBoss!;
            float next = 0f;
            yield return Until("boss-beaten", LimitSec, () =>
            {
                if (Flag("bossDefeated")) return true;
                Strike(boss, ref next);
                return false;
            });
            next = 0f;
            yield return Until("wizards-fall", LimitSec, () =>
            {
                if (AllLie) return true;
                if (Time.unscaledTime < next) return false;
                foreach (int slot in new[] { 0, Guest })
                {
                    float now = 0f;
                    if (!Wizard(slot).IsDead) Strike(Wizard(slot), ref now);
                }
                next = Time.unscaledTime + BlowEverySec;
                return false;
            });

            Order("go", Won);
            yield return Within(WonSec + 1f, () => GuestSays() != "");
            string said = GuestSays();
            Check("moment", said.StartsWith("wizards first"), $"the guest says \"{said}\"");
            Check("won-there", said.EndsWith(" 1 title") && _titles == 1, $"the guest says \"{said}\", titles on the host: {_titles}");
            Order("go", Exit);
            yield return Within(ExitSec + 1f, () => GuestSays() != "");
            Check("exit-there", GuestSays() == Exit && Flag("exitSpawned"), $"the guest says \"{GuestSays()}\", on the host: {Flag("exitSpawned")}");
        }

        private static void Strike(Entity target, ref float next)
        {
            if (target == null || Time.unscaledTime < next) return;
            next = Time.unscaledTime + BlowEverySec;
            target.health.TakeDamage(new AttackInfo { skillID = "BossLastBlowTest", damage = 99999, showDamageEffect = false });
        }

        private void Check(string name, bool good, string detail)
        {
            if (good) Test.Pass(name, detail);
            else Test.Fail(name, detail);
        }

        protected override void Judge(bool isHost) { } // the host asks the guest on the way

        // -- Guest -----------------------------------------------------------------------------

        private float _askedAt;

        protected override void Obey(string[] order, bool isNew, float now)
        {
            if (Test.IsHostRole) return;
            if (isNew) _askedAt = now;
            if (order[1] == "early")
            {
                if (order[2] == Watch)
                {
                    _crosses = true;
                    Answer(order, Ready);
                    return;
                }
                _room = SceneThings.One<BossRoomEventHandler>();
                if (_room == null) return;
                _crosses = false;
                Answer(order, $"{(_crossed ? "crossed" : "nothing was tested, never crossed")}, {(Flag("bossSpawned") || !Strip(_room).enabled ? "began" : "waits")}");
                return;
            }
            if (order[1] == "arm")
            {
                if (isNew)
                {
                    _wizardsFirst = false;
                    _titles = 0;
                    _room = SceneThings.One<BossRoomEventHandler>();
                    EnemyStateSync.DeathLate = DeathLate;
                }
                if (!Flag("bossSpawned") || !(TheBoss is Boss his) || !(EnemyStateSync.IdOf(his.fsm) is EnemyNetId known)) return;
                if (_heldId == 0)
                {
                    _heldId = known.Id;
                    Diagnostics.SyncRecorder.NewsHeld(true, _heldId);
                }
                Answer(order, Ready);
                return;
            }
            if (order[2] == Won)
            {
                if (_titles > 0 || now - _askedAt > WonSec) Answer(order, $"{(_wizardsFirst ? "wizards" : "boss")} first, {_titles} title");
            }
            else if (Flag("exitSpawned")) Answer(order, Exit);
            else if (now - _askedAt > ExitSec) Answer(order, $"no exit; beaten {Flag("bossDefeated")}, gone {Flag("bossDespawned")}");
        }

        private static Collider2D Strip(BossRoomEventHandler room) => (Collider2D)AccessTools.Field(typeof(BossRoomEventHandler), "triggerCollider").GetValue(room);

        // Guest: the engine names the wizard whose body still stands where it was in the level before.
        private void CrossWhileItLoads()
        {
            if (!_crosses || _crossed || !LoadingScreen.loading || Wizard(0) == null) return;
            var room = SceneThings.One<BossRoomEventHandler>();
            var feet = Wizard(0).GetComponentsInChildren<Collider2D>(true).FirstOrDefault(c => c.name == "AllyFloorContact");
            if (room == null || feet == null || Strip(room) == null || !Strip(room).enabled) return;
            _crossed = true;
            Diagnostics.SyncRecorder.StepApart("the strip of the boss room is crossed on this screen only, while the floor still loads");
            AccessTools.DeclaredMethod(typeof(BossRoomEventHandler), "OnTriggerEnter2D").Invoke(room, new object[] { feet });
        }

        public new void Tick(float now)
        {
            base.Tick(now);
            if (!Test.IsHostRole) CrossWhileItLoads();
            // The comparison lets off this boss alone, and only until it has fallen here too.
            if (_heldId > 0 && TheBoss is Boss fallen && fallen.fsm != null && fallen.fsm.currentStateName == "Dead")
            {
                Diagnostics.SyncRecorder.NewsHeld(false, _heldId);
                _heldId = -1;
            }
            if (Test.IsHostRole || _room == null || _wizardsFirst || !AllLie) return;
            Boss? boss = TheBoss;
            _wizardsFirst = boss != null && boss.fsm != null && boss.fsm.currentStateName != "Dead" && !Flag("bossDefeated");
        }
    }
}
#endif
