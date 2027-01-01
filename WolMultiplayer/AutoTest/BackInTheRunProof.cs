#if DEBUG
using System;
using System.Collections;
using System.Linq;
using UnityEngine;
using WolMultiplayer.Diagnostics;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // back-in-the-run   the guest loses its connection in a run with random builds before it has rolled its own, and platinum is found while it dials in again
    //   build-after-return         it rolls now: at least one relic, and relics, arcana and outfit are the same on both screens
    //   platinum-while-joining     what was found while its level loaded is in its wallet, once
    //   platinum-in-the-file       and in the file of its save, where it was before the wizard stood: the game itself writes it with the next floor only
    // Without the fixes: in RandomBuildSync.cs, IsBack, begin with "return;"; in BuyerPlatinum.cs, Receive, "if (wallet != null)" for the first condition.
    // Expected then: build-after-return fails (no relic on the host), platinum-while-joining and platinum-in-the-file fail (the sum of before). There are no random builds and no platinum in versus.
    [Scenario("back-in-the-run")]
    internal sealed class BackInTheRunProof : SweepSession, IAutoTestScenario
    {
        private const string Scene = "IceBossLevel"; // empty, always the same
        private const int Gems = 7;
        private const float LimitSec = 30f;
        private bool _dropped;

        public BackInTheRunProof(IScenarioHost test) : base(test, false) { }

        protected override bool MayLoseConnection => true;
        protected override bool ComesBack => true;

        protected override IEnumerator Play()
        {
            yield return Load(Scene);
            Order("wallet", "before");
            yield return Until("guest-counted", LimitSec, () => GuestSays() != "");
            int before = int.Parse(GuestSays());
            // The builds are given out on the host, and the guest is gone before it hears of them.
            GameController.runModifier.AddMod(new RandRunMod { useOnLevelWasLoaded = false, useOnLoadComplete = false });
            Wizard(Guest).RandomizeBuild(true, true, true);
            if (!RandomBuildSync.Awaits(Guest) || Wizard(Guest).inventory.itemDict.Count > 0) Test.Fail("build-was-due", $"the host does not wait for the guest's build: {Build()}");
            Order("drop");
            yield return Until("guest-left", LimitSec, () => Departures.IsAway(Guest));
            yield return Until("guest-dials-in", ComeBackLimitSec, () => NetManager.IsSlotConnected(Guest));
            PickupSyncPatch.SendEvent(PickupSyncPatch.KindPlat, 0, w => w.Write(Gems));
            yield return Until("guest-came-back", ComeBackLimitSec + 10f, () => EveryGuest(g => g.CameBack));
            Say.Settled = true;
            Order("build");
            bool Same() => Wizard(Guest).inventory.itemDict.Count > 0 && GuestSays() == Build();
            yield return Within(LimitSec, Same);
            Check("build-after-return", Same(), $"host: {Build()}; guest: {GuestSays()}");
            Order("wallet", "after");
            yield return Within(LimitSec, () => GuestSays() == (before + Gems).ToString());
            Check("platinum-while-joining", GuestSays() == (before + Gems).ToString(), $"the guest had {before}, {Gems} were found while it came back, and it has {GuestSays()}");
            Order("file");
            yield return Until("guest-read-its-file", LimitSec, () => GuestSays() != "");
            Check("platinum-in-the-file", GuestSays() == (before + Gems).ToString(), $"the guest had {before}, {Gems} were found while it came back, and its file has {GuestSays()}");
            Test.Note("sync-from", NetManager.LocalClockMs.ToString()); // read by scripts/compare-run.ps1
            yield return Wait(5f);
        }

        private void Check(string name, bool good, string what)
        {
            if (good) Test.Pass(name, what);
            else Test.Fail(name, what);
        }

        private static string Build()
        {
            var wizard = Wizard(Guest);
            return $"relics {string.Join(",", wizard.inventory.itemDict.Keys.OrderBy(id => id, StringComparer.Ordinal).ToArray())} arcana "
                + string.Join(",", wizard.assignedSkills.Select(skill => skill == null ? "-" : skill.skillID).ToArray()) + " outfit " + wizard.outfitID;
        }

        protected override void Obey(string[] order, bool isNew, float now)
        {
            if (Test.IsHostRole) return;
            if (order[1] == "drop" && !_dropped)
            {
                _dropped = true;
                SyncRecorder.EndFile(forGood: false); // cut off, this screen cannot show what the host shows
                Test.Note("dropped", F4HardDrop.Execute());
            }
            else if (Wizard(Guest) == null) return;
            else if (order[1] == "build") Answer(order, Build());
            else if (order[1] == "wallet" && Player.platWallet != null) Answer(order, Player.platWallet.balance.ToString());
            else if (order[1] == "file" && isNew) Answer(order, SaveLedger.OnDisk()["platinum"]);
        }

        protected override void Judge(bool isHost) { } // the host asks the guest
    }
}
#endif
