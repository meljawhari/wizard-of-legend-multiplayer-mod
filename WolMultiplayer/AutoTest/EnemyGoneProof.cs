#if DEBUG
using System;
using System.Collections;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // enemy-gone   in an empty boss room: a guest keeps no enemy that the host does not have
    //   gone-dove    the guest has a dove that waits for the host's word. The host says that it was there and, a few frames
    //                later, that it is gone: in a real session the two messages can come in two frames of the guest
    //                (enemies-wind 2026-12-27_18-34-34). It must get its id and then go
    //   last-net     the host loses an enemy and says nothing. The guest must notice by itself
    //   others-stay  and keep the one beside it, which the host still has
    //   last-one     then the host loses that one too and has none left
    // The net waits on purpose: 100 messages, and it looks at every 20th. That is 5 to 8 s by the frame rate. The invariants are
    // told of just these two enemies, and that the guest may show each for so long after the host's has gone.
    //
    // Without the fixes: EnemyStateSync.cs, HostSayItIsGone sends nothing: gone-dove fails. In play HostAnnounce calls it
    // (SceneEnemySyncPatch.cs, by HostAnnounceGone), here the test does.
    // EnemyStateSync.cs, ClientReceive without TakeAwayLeftBehind: last-net, others-stay and last-one fail.
    // EnemyStateSync.cs, HostTick without RollCall: last-one fails, the host then sends nothing that the guest could count.
    [Scenario("enemy-gone")]
    internal sealed class EnemyGoneProof : SweepSession, IAutoTestScenario
    {
        private const string Room = "IceBossLevel", Dove = "Dove", Kind = "Ghoul", Waits = "waits", Named = "named", Has = "has", Gone = "gone", OnlyTheOther = "only the other";
        private const float LimitSec = 20f, GoneSec = 3f, NetSec = 12f;
        private const float ShownSec = 8f; // counted from a second after the loss, when the last view with the enemy is too old
        private readonly BoolVarStatMod _survive = new BoolVarStatMod("EnemyGone", true, 0);
        private Enemy? _dove; // guest
        private bool _named, _had;

        public EnemyGoneProof(IScenarioHost test) : base(test, false) { }

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            yield return Load(Room);
            yield return Until("wizards-free", 30f, () => IsFree(Wizard(0)) && IsFree(Wizard(Guest)));
            Vector2 middle = SceneThings.One<BossRoomEventHandler>().transform.Find("BossSpawnPosition").position;

            Order("arm", Dove, Number(middle.x), Number(middle.y));
            yield return Until("guest-has-a-dove", LimitSec, () => GuestSays() == Waits);
            int id = EnemyStateSync.HostSayItWasThere(Dove, middle);
            yield return Within(LimitSec, () => GuestSays() == Named);
            bool named = GuestSays() == Named;
            EnemyStateSync.HostSayItIsGone(id);
            yield return Within(GoneSec, () => GuestSays() == Gone);
            Check("gone-dove", named && GuestSays() == Gone, $"dove {id} on the guest: {GuestSays()}");

            Enemy Put(Vector2 at) => Enemy.Spawn(Kind, at, Level.levelContainer, false, true, false, true, false);
            Enemy lost = Put(middle + Vector2.left), stays = Put(middle + Vector2.right);
            yield return Within(3f, () => EnemyStateSync.HasId(lost) && EnemyStateSync.HasId(stays));
            foreach (var enemy in new[] { lost, stays }) enemy.health.deathProof.AddMod(_survive);
            int its = lost.GetComponent<EnemyNetId>().Id, other = stays.GetComponent<EnemyNetId>().Id;
            Order("arm", Kind, its.ToString(), other.ToString());
            yield return Until("guest-has-both", LimitSec, () => GuestSays() == Has);
            yield return Wait(1f);
            float lostAt = Time.unscaledTime;
            EnemyStateSync.LoseWithoutAWord(lost);
            yield return Within(NetSec, () => GuestSays() != Has);
            string said = GuestSays(), after = $"after {Time.unscaledTime - lostAt:F1} s";
            Check("last-net", said == OnlyTheOther || said == Gone, $"the host lost {its} and kept {other}; {after} the guest has: {Shown(said)}");
            Check("others-stay", said == OnlyTheOther, $"the guest has: {Shown(said)}");

            lostAt = Time.unscaledTime;
            EnemyStateSync.LoseWithoutAWord(stays);
            yield return Within(NetSec, () => GuestSays() == Gone);
            said = GuestSays();
            Check("last-one", said == Gone, $"the host lost {other} too; after {Time.unscaledTime - lostAt:F1} s the guest has: {Shown(said)}");
            yield return Wait(1.5f);
        }

        private static string Shown(string said) => said == Has ? "both" : said == Gone ? "none" : said;

        private static string Number(float value) => value.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
        private static float Number(string text) => float.Parse(text, System.Globalization.CultureInfo.InvariantCulture);

        protected override void Obey(string[] order, bool isNew, float now)
        {
            if (Wizard(0) == null || Wizard(Guest) == null) return;
            foreach (int slot in new[] { 0, Guest })
                if (!Wizard(slot).health.deathProof.CurrentValue) Wizard(slot).health.deathProof.AddMod(_survive);
            if (Test.IsHostRole || order[1] != "arm") return;
            if (order[2] == Dove)
            {
                if (isNew)
                {
                    _named = false;
                    Diagnostics.SyncRecorder.StepApart("a dove of this screen only");
                    _dove = Enemy.Spawn(Dove, new Vector3(Number(order[3]), Number(order[4]), 0f), Level.levelContainer, false, false, false, true, false);
                }
                if (_named) Answer(order, _dove == null ? Gone : Named);
                else if (_dove != null)
                {
                    _named = EnemyStateSync.HasId(_dove);
                    Answer(order, _named ? Named : SceneEnemySync.UnboundCount > 0 ? Waits : "");
                }
                return;
            }
            if (isNew)
            {
                _had = false;
                foreach (string id in new[] { order[3], order[4] })
                    Invariants.Announce(SyncWatch.ExtraKey("enemy", int.Parse(id)), ShownSec);
            }
            bool its = EnemyStateSync.TryGetEnemy(int.Parse(order[3]), out _), other = EnemyStateSync.TryGetEnemy(int.Parse(order[4]), out _);
            _had |= its && other;
            if (_had) Answer(order, its ? Has : other ? OnlyTheOther : Gone);
        }

        protected override void Judge(bool isHost) { } // the host asks the guest on the way

        private void Check(string name, bool good, string detail)
        {
            if (good) Test.Pass(name, detail);
            else Test.Fail(name, detail);
        }
    }
}
#endif
