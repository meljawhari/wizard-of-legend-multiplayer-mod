using System.Linq;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // A run with random builds (RunChoiceSync): on the first floor every wizard gets an outfit, a relic and arcana out of what
    // the save has unlocked. The game rolls for each wizard on every screen. Here everybody rolls for the own wizard, out of the
    // own save. Outfit and arcana travel in PlayerConfig as always; the relic goes to the host first, which puts it on that
    // wizard and tells the others (RunRestore).
    // Who loses the connection before that rolls after the return, once it has taken over the run (OwedBuilds). A newcomer in that place does not.
    [ModFeature]
    internal static class RandomBuildSync
    {
        private const string ModId = "RandomRun";

        // Host, by slot.
        private static readonly OwedBuilds _builds = new OwedBuilds(NetManager.MaxSlots);
        private static readonly float[] _rolledAt = new float[NetManager.MaxSlots]; // unscaled time
        private static readonly string?[] _relics = new string[NetManager.MaxSlots];

        /// <summary>Host: the relic of this wizard has not come yet, so its list says nothing.</summary>
        internal static bool Awaits(int slot) => _builds.Awaits(slot);

        private static void Init(BepInEx.Configuration.ConfigFile cfg) => Pump.Add(675, "random builds", () => { if (NetManager.IsHost) GiveRelics(); else if (_rollsLate) RollNow(); });

        private static void Patch(Harmony h)
        {
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(RandomBuildSync), name);
            h.Patch(AccessTools.Method(typeof(Player), nameof(Player.RandomizeBuild)), prefix: Own(nameof(RollPrefix)), postfix: Own(nameof(RollPostfix)));
            h.Patch(AccessTools.Method(AccessTools.Inner(typeof(RandRunMod), "<AnnounceRandItems>c__Iterator0"), "MoveNext"),
                prefix: Own(nameof(AnnouncePrefix)), finalizer: Own(nameof(AnnounceFinalizer)));
        }

        private static void OnPeerLeft(int slot) => _builds.Left(slot, _relics[slot] != null);

        /// <summary>Host: the place is free for anybody.</summary>
        internal static void Forget(int slot)
        {
            _builds.Forget(slot);
            _relics[slot] = null;
        }

        private static void Done(int slot)
        {
            _builds.Done(slot);
            _relics[slot] = null;
        }

        private static void OnSessionEnd()
        {
            for (int slot = 0; slot < _relics.Length; slot++) Forget(slot);
            _rollsLate = false;
        }

        /// <summary>Host: this guest has taken over the run.</summary>
        internal static void IsBack(int slot)
        {
            if (!_builds.Back(slot, GameController.runModifier != null && GameController.runModifier.HasMod(ModId) && Globals.InGameScene(""))) return;
            _rolledAt[slot] = Time.unscaledTime;
            NetManager.SendToSlot(slot, MsgType.HubChoice, RunChoiceWire.Write(new RunChoiceNews
            {
                Answer = RunAnswer.Roll, Choice = RunChoice.RandomBuild, Slot = (byte)slot, Taken = RunChoiceSync.InForce()
            }));
            Plugin.Log.LogInfo($"[Hub] Slot {slot} left before its random build was rolled, and rolls it now");
        }

        private static bool _rollsLate; // guest

        internal static void RollLate() => _rollsLate = true;

        // As RandRunMod.Activate does for each wizard.
        private static void RollNow()
        {
            Player? own = SessionLoadout.OwnWizard();
            if (own == null || LoadingScreen.loading || RunRestore.Waiting || own.IsDead) return;
            _rollsLate = false;
            RunRestore.ForgetList(own.playerID);
            own.RandomizeBuild(own.outfitID != "Pride", true, true);
            GameUI.BroadcastNoticeMessage(RunChoices.Text(new RunChoiceNews { Answer = RunAnswer.Roll, Choice = RunChoice.RandomBuild }, ""));
        }

        private static bool RollPrefix(Player __instance)
        {
            if (!NetManager.SessionActive || __instance.playerID == SessionLoadout.OwnSlot) return true;
            __instance.inventory.ClearInventory(true, false, false, false); // as the game before it gives the new one
            if (NetManager.IsHost) _builds.GivenOut(__instance.playerID, NetManager.IsSlotConnected(__instance.playerID));
            _rolledAt[__instance.playerID] = Time.unscaledTime;
            return false;
        }

        private static void RollPostfix(Player __instance)
        {
            if (!NetManager.IsConnected || NetManager.IsHost || __instance.playerID != SessionLoadout.OwnSlot) return;
            string relic = __instance.inventory.itemDict.Keys.First();
            NetManager.SendMsg(MsgType.HubChoice, RunChoiceWire.WriteRelic(relic)); // before the PlayerConfig with the rest
            Plugin.Log.LogInfo($"[Hub] The random build has {relic}");
        }

        // A guest may be on the new floor before the host is.
        internal static void HostReceive(int slot, string relic)
        {
            bool given = !GameController.runModifier.HasMod(ModId) || (Globals.InGameScene("") && !_builds.Awaits(slot));
            if (given || !LootManager.completeItemDict.TryGetValue(relic, out Item item) || item.combineOnly)
            {
                ThrottledLog.Info("random build", $"[Hub] Slot {slot} cannot have the relic {ThrottledLog.Printable(relic, 64)} from a random build", burst: 5);
                GoOnWithout(slot, refused: true);
                return;
            }
            _relics[slot] = relic;
            GuestClaims.NewBuild(slot);
        }

        // The wizard has the relics that it has on the host; the next list (RunRestore) tells its player so.
        private static void GoOnWithout(int slot, bool refused)
        {
            if (!_builds.Awaits(slot) || _relics[slot] != null || RunChoices.RelicComes(Time.unscaledTime - _rolledAt[slot], refused)) return;
            Done(slot);
            Plugin.Log.LogWarning($"[Hub] The random build of slot {slot} goes on without its relic ({(refused ? "refused" : "it never came")}).");
        }

        private static void GiveRelics()
        {
            for (int slot = 0; slot < _relics.Length; slot++)
            {
                if (!_builds.Awaits(slot)) continue;
                if (_relics[slot] == null)
                {
                    GoOnWithout(slot, refused: false);
                    continue;
                }
                Player wizard = GameController.playerScripts[slot];
                if (!SessionLoadout.HasStarted(wizard)) continue;
                wizard.inventory.AddItem(_relics[slot], false, false);
                Done(slot);
            }
        }

        // The game shows every wizard its relic on the bar of that wizard, and only two have one.
        private static void AnnouncePrefix(out Player[]? __state)
        {
            __state = null;
            Player? own = NetManager.SessionActive ? SessionLoadout.OwnWizard() : null;
            if (own == null) return;
            __state = GameController.activePlayers;
            GameController.activePlayers = new[] { own };
        }

        private static void AnnounceFinalizer(Player[]? __state)
        {
            if (__state != null) GameController.activePlayers = __state;
        }
    }
}
