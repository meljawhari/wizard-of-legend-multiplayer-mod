using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Every screen runs the relics of every wizard. What a relic decides at random must be decided
    // once, or the wizard has other arcana or other cooldowns on every screen:
    //   - RandomSkillAfterUse swaps an arcana that was used often. The player's own computer counts,
    //     and picks from the arcana this player has unlocked; PlayerConfig carries the new one at once.
    //   - LoseArcanaRelicOnHurtChance takes an arcana or a relic after a hit. Hits are the host's,
    //     so the host picks (LootEvent kind 13).
    //   - ResetCDChance and WaterArcanaCountItem shorten cooldowns when an arcana is used. The player's
    //     own computer rolls and acts at once; the others wait for its roll (LootEvent kind 14).
    //   - AltElementLowersCD takes two seconds off the arcana before, if the next one of another element comes within 1.5 s of the game's time. At the very end of
    //     that, one screen's clock said yes and the others' no: 2 s of cooldown apart (moments-random-fight 2026-12-29_14-46-28, 299.4 s). The player's own computer
    //     says it, in the same way as a roll.
    //   - FreeDashChargesOnKillChance rolls after a kill. Kills are the host's, so the host rolls.
    //   - IgnoreDeathChance rolls when a blow would fell. The host rolls and tells, so that the relic's
    //     bar and its time of being safe show on the other screens too.
    //   - DeathProofCrown does the same once in a level, without a roll. It has to be told as well: while a guest shows
    //     a hit, the mod keeps the wizard alive (WizardHitSync), and a relic that finds it safe already does nothing.
    //   - PlatFinderItem rolls for each part of the map that appears. Only the host's roll counts (only it
    //     drops loot), so only the host rolls, and tells: the "!" over the wizard means that platinum lies there.
    //   - WaveDamageUp may leave the signature charged when it is used. The roll goes by the press (AttackDice.SignatureRoll), so no screen has to
    //     wait. Before, a guest could empty a meter that stayed full on the host, and charge it again with sound and burst 0.2 s later
    //     (relics-7 2026-12-28_03-13-07, 83.5 s), or show one as full that the host had emptied.
    //   - HealOnCrit and VampireSet heal with each critical hit. A guest rolls that too, for blows that it only shows: its own wizard had 242 health for 0.1 s and the
    //     host 241 (moments-random 2026-12-29_16-41-53, 144.6 s). The host heals, and its health and number come to all.
    // Five relics have a chance that grows with the unlocked arcana of an element that the wizard has equipped.
    // Whatever is equipped counts here: the game would look into the save of the screen's own player.
    // Relics that make something appear by chance are in RelicStrikes, those that roll with a cast in
    // AttackDice. What only changes damage or looks is left alone: the host's damage counts anyway.
    [ModFeature]
    internal static class RelicChance
    {
        private static readonly RelicRolls _rolls = new RelicRolls();
        private static float? _given;  // the roll of another computer, for the relic that runs now
        private static float? _rolled; // the one made here, to be told
        private static bool _repeating;
        private static PlatFinderItem? _finding; // host: the relic that looks at its roll now
        private const int AlertEmote = 2;        // as PlatFinderItem.OnMinimapReveal shows it

        private static bool IsGuest => NetManager.IsConnected && !NetManager.IsHost;

        private static readonly AccessTools.FieldRef<IgnoreDeathChance, ChaosQuickStopwatch> Safe =
            AccessTools.FieldRefAccess<IgnoreDeathChance, ChaosQuickStopwatch>("activeStopwatch");
        private static readonly AccessTools.FieldRef<DeathProofCrown, ChaosQuickStopwatch> CrownSafe =
            AccessTools.FieldRefAccess<DeathProofCrown, ChaosQuickStopwatch>("activeStopwatch");

        private static void Init(BepInEx.Configuration.ConfigFile cfg)
        {
            NetManager.Handle(MsgType.DeathCheated, (from, data) =>
            {
                byte slot = SlotNewsWire.ReadDeath(data, out bool crown);
                CheatedDeath(slot, crown);
            });
            NetManager.Handle(MsgType.PlatFound, (from, data) => FoundPlat(SlotNewsWire.Read(data)));
        }

        private static void Patch(Harmony h)
        {
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(RelicChance), name);

            h.Patch(AccessTools.Method(typeof(RandomSkillAfterUse), "HandleSkillUse"),
                prefix: Own(nameof(SwapPrefix)), postfix: Own(nameof(SwapPostfix)));
            h.Patch(AccessTools.Method(typeof(LoseArcanaRelicOnHurtChance), "OnTakeDamage"),
                prefix: Own(nameof(LossPrefix)), postfix: Own(nameof(LossPostfix)));

            var roll = Own(nameof(UseRoll));
            h.Patch(AccessTools.Method(typeof(ResetCDChance), "ResetCD"),
                prefix: Own(nameof(ResetPrefix)), postfix: Own(nameof(ResetPostfix)), transpiler: roll);
            h.Patch(AccessTools.Method(typeof(WaterArcanaCountItem), "OnSkillExec"),
                prefix: Own(nameof(WaterPrefix)), postfix: Own(nameof(WaterPostfix)), transpiler: roll);
            h.Patch(AccessTools.Method(typeof(AltElementLowersCD), "OnSkillEnter"),
                prefix: Own(nameof(ElementPrefix)), postfix: Own(nameof(ElementPostfix)));
            h.Patch(AccessTools.Method(typeof(FreeDashChargesOnKillChance), "HandleKillEvent"),
                prefix: Own(nameof(KillPrefix)), postfix: Own(nameof(KillPostfix)), transpiler: roll);
            h.Patch(AccessTools.Method(typeof(Player), "HandleOverdrive"), transpiler: Own(nameof(UseSignatureRoll)));
            h.Patch(AccessTools.Method(typeof(EleArcanaUnlockCountItem), "ArcanaConditional"), postfix: Own(nameof(CountsPostfix)));
            h.Patch(AccessTools.Method(typeof(IgnoreDeathChance), "OnTakeDamageEvent"),
                prefix: Own(nameof(DeathPrefix)), postfix: Own(nameof(DeathPostfix)));
            h.Patch(AccessTools.Method(typeof(DeathProofCrown), "OnTakeDamageEvent"),
                prefix: Own(nameof(DeathPrefix)), postfix: Own(nameof(DeathPostfix)));
            h.Patch(AccessTools.Method(typeof(PlatFinderItem), "OnMinimapReveal"),
                prefix: Own(nameof(FinderPrefix)), finalizer: Own(nameof(FinderOver)));
            h.Patch(AccessTools.Method(typeof(LootManager), "DropPlat"), prefix: Own(nameof(PlatPrefix)));
        }

        private static IEnumerable<Action> PatchParts(Harmony h)
        {
            var crit = new HarmonyMethod(typeof(RelicChance), nameof(CritPrefix));
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(HealOnCrit), "OnCritEvent"), prefix: crit);
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(VampireSet), "OnCritEvent"), prefix: crit);
        }

        // Both only heal there.
        private static bool CritPrefix() => !IsGuest;

        // -- Platinum is found on the map --------------------------------------------------------

        private static bool FinderPrefix(PlatFinderItem __instance)
        {
            if (IsGuest) return false;
            _finding = __instance;
            return true;
        }

        private static void FinderOver() => _finding = null; // also after an error

        private static void PlatPrefix()
        {
            var wizard = _finding != null ? _finding.parentEntity as Player : null;
            if (wizard != null && NetManager.IsHost && NetManager.SessionActive)
                NetManager.SendMsg(MsgType.PlatFound, SlotNewsWire.Write((byte)wizard.playerID));
        }

        private static void FoundPlat(byte slot)
        {
            var wizards = GameController.playerScripts;
            var wizard = wizards != null && slot < wizards.Length ? wizards[slot] : null;
            if (wizard != null) RunChoiceSync.Emote(AlertEmote, wizard.transform.position + Vector3.up);
        }

        private static void OnSessionEnd() => _rolls.Clear();
        private static void ForgetGone() => _rolls.ForgetOld(Time.unscaledTime); // 7 MB in soak-coop-3p 2026-12-30_08-35-52

        private static void CountsPostfix(Player.SkillState? __0, ElementType ___element, ref bool __result)
        {
            if (NetManager.SessionActive && __0 != null) __result = __0.element == ___element;
        }

        // -- A death is ignored --------------------------------------------------------------------

        private static bool KeepsAlive(Item relic) =>
            relic is DeathProofCrown crown ? CrownSafe(crown).IsRunning : Safe((IgnoreDeathChance)relic).IsRunning;

        private static void DeathPrefix(Item __instance, out bool __state) => __state = KeepsAlive(__instance);

        private static void DeathPostfix(Item __instance, bool __state)
        {
            if (!__state && NetManager.IsHost && NetManager.SessionActive && KeepsAlive(__instance) && __instance.parentPlayer != null)
                NetManager.SendMsg(MsgType.DeathCheated, SlotNewsWire.WriteDeath((byte)__instance.parentPlayer.playerID, __instance is DeathProofCrown));
        }

        // The crown also fills the signature; that comes with the host's charge (OwnActionPrediction.ApplyCharge).
        private static void CheatedDeath(byte slot, bool crown)
        {
            var wizards = GameController.playerScripts;
            var wizard = wizards != null && slot < wizards.Length ? wizards[slot] : null;
            if (wizard == null || wizard.inventory == null) return;
            foreach (var pair in wizard.inventory.itemDict)
                if ((crown ? pair.Value is DeathProofCrown : pair.Value is IgnoreDeathChance) && !KeepsAlive(pair.Value))
                    wizard.StartCoroutine((System.Collections.IEnumerator)AccessTools.DeclaredMethod(pair.Value.GetType(), "StartDeathProof")
                        .Invoke(pair.Value, new object[] { wizard }));
        }

        // -- An arcana is swapped ---------------------------------------------------------------

        private static bool SwapPrefix(Player.SkillState __0) =>
            !NetManager.IsConnected || __0 == null || __0.parent == null || __0.parent.playerID == NetManager.OwnSlot;

        private static void SwapPostfix() => PlayerConfigSync.Hurry(); // sends nothing if nothing has changed

        // -- An arcana or a relic is lost -------------------------------------------------------

        private static bool LossPrefix(ref Player.SkillState? ___skillToSteal, ref Item? ___itemToSteal)
        {
            ___skillToSteal = null; // what is there afterwards was taken now
            ___itemToSteal = null;
            return !IsGuest;
        }

        private static void LossPostfix(Item __instance, Player.SkillState? ___skillToSteal, Item? ___itemToSteal)
        {
            if (!NetManager.IsConnected || !NetManager.IsHost || (___skillToSteal == null && ___itemToSteal == null)) return;
            bool arcana = ___skillToSteal != null;
            string id = arcana ? ___skillToSteal!.skillID : ___itemToSteal!.ID;
            Plugin.Log.LogInfo($"[Relic] P{__instance.parentPlayer.playerID} loses {id}");
            PickupSyncPatch.SendEvent(PickupSyncPatch.KindLoss, (byte)__instance.parentPlayer.playerID, w =>
            {
                w.Write(arcana);
                w.Write(id);
            });
        }

        // Guest, from PickupSyncPatch.
        internal static void ApplyLoss(Player? wizard, bool arcana, string id)
        {
            if (wizard == null) return;
            if (arcana) wizard.RemoveSkill(id);
            else wizard.inventory.RemoveItem(id, false, true);
            Plugin.Log.LogInfo($"[Relic] P{wizard.playerID} loses {ThrottledLog.Printable(id, 64)}");
            // The host gives an arcana back to a wizard whose player still claims to have it.
            if (wizard.playerID == NetManager.OwnSlot) PlayerConfigSync.Hurry();
        }

        // -- Rolls ------------------------------------------------------------------------------

        private static bool ResetPrefix(ResetCDChance __instance, string __0) =>
            OwnerRolls(__instance, __0, Again(__instance, "ResetCD", __0));

        private static void ResetPostfix(Item __instance, string __0) => Tell(__instance, __0);

        private static bool WaterPrefix(WaterArcanaCountItem __instance, Player.SkillState? __0) =>
            OwnerRolls(__instance, __0 != null ? __0.skillID : "", Again(__instance, "OnSkillExec", __0));

        private static void WaterPostfix(Item __instance, Player.SkillState? __0) =>
            Tell(__instance, __0 != null ? __0.skillID : "");

        private static readonly AccessTools.FieldRef<AltElementLowersCD, ChaosQuickStopwatch> SinceTheLast =
            AccessTools.FieldRefAccess<AltElementLowersCD, ChaosQuickStopwatch>("waitStopwatch");

        private static bool ElementPrefix(AltElementLowersCD __instance, Player.SkillState? __0)
        {
            if (__0 == null) return true; // the game does nothing then
            if (!OwnerRolls(__instance, __0.skillID, Again(__instance, "OnSkillEnter", __0))) return false;
            var clock = SinceTheLast(__instance);
            bool runs = RelicRolls.StillRuns(_given, clock.IsRunning);
            if (_given == null) _rolled = RelicRolls.OfTime(runs);
            else if (clock.IsRunning != runs) clock.IsRunning = runs;
            return true;
        }

        private static void ElementPostfix(Item __instance, Player.SkillState? __0)
        {
            if (__0 != null) Tell(__instance, __0.skillID);
        }

        private static bool KillPrefix()
        {
            _rolled = null;
            return _repeating || !IsGuest;
        }

        private static void KillPostfix(Item __instance)
        {
            if (NetManager.IsHost) Tell(__instance, "");
        }

        private static bool OwnerRolls(Item relic, string arcana, Action again)
        {
            _rolled = null;
            if (_repeating || !NetManager.IsConnected || relic.parentPlayer == null
                || relic.parentPlayer.playerID == NetManager.OwnSlot) return true;
            _given = null;
            if (!_rolls.Use(KeyOf(relic.parentPlayer.playerID, relic.ID, arcana), Time.unscaledTime, again, out float roll)) return false;
            _given = roll;
            return true;
        }

        private static string KeyOf(int slot, string relic, string arcana) => slot + "/" + relic + "/" + arcana;

        private static void Tell(Item relic, string arcana)
        {
            _given = null;
            if (_rolled == null || !NetManager.IsConnected || relic.parentPlayer == null) return;
            float roll = _rolled.Value;
            _rolled = null;
            RunRestore.TellIfNew(relic.parentPlayer.playerID, relic.ID);
            PickupSyncPatch.SendEvent(PickupSyncPatch.KindRoll, (byte)relic.parentPlayer.playerID, w =>
            {
                w.Write(relic.ID);
                w.Write(arcana);
                w.Write(roll);
            });
        }

        /// <summary>Host: a guest rolls for these. A roll without its moment on the host has no effect.</summary>
        internal static bool GuestRolls(string relic) =>
            relic == ResetCDChance.staticID || relic == WaterArcanaCountItem.staticID || relic == AltElementLowersCD.staticID;

        // From PickupSyncPatch.
        internal static void ApplyRoll(Player? wizard, string relic, string arcana, float roll)
        {
            if (wizard == null || wizard.inventory == null) return;
            RunRestore.PutOnIfTold(wizard, relic);
            if (GuestRolls(relic))
            {
                if (wizard.playerID == NetManager.OwnSlot) return;
                Repeat(_rolls.Arrive(KeyOf(wizard.playerID, relic, arcana), Time.unscaledTime, roll), roll);
            }
            else if (relic == FreeDashChargesOnKillChance.staticID && IsGuest
                     && wizard.inventory.itemDict.TryGetValue(relic, out Item item))
                Repeat(Again(item, "HandleKillEvent", null, null), roll); // it looks at neither
        }

        private static Action Again(Item relic, string method, params object?[] with) =>
            () => AccessTools.Method(relic.GetType(), method).Invoke(relic, with);

        private static void Repeat(Action? moment, float roll)
        {
            if (moment == null) return;
            _repeating = true;
            _given = roll;
            try { moment(); }
            finally
            {
                _repeating = false;
                _given = null;
            }
        }

        private static IEnumerable<CodeInstruction> UseRoll(IEnumerable<CodeInstruction> code)
        {
            var value = AccessTools.PropertyGetter(typeof(UnityEngine.Random), "value");
            foreach (var instruction in code)
            {
                if (instruction.Calls(value)) instruction.operand = AccessTools.Method(typeof(RelicChance), nameof(Roll));
                yield return instruction;
            }
        }

        private static IEnumerable<CodeInstruction> UseSignatureRoll(IEnumerable<CodeInstruction> code)
        {
            var value = AccessTools.PropertyGetter(typeof(UnityEngine.Random), "value");
            bool found = false;
            foreach (var instruction in code)
            {
                if (!instruction.Calls(value)) { yield return instruction; continue; }
                found = true;
                instruction.opcode = System.Reflection.Emit.OpCodes.Ldarg_0; // keeps its labels
                instruction.operand = null;
                yield return instruction;
                yield return new CodeInstruction(System.Reflection.Emit.OpCodes.Call, AccessTools.Method(typeof(AttackDice), nameof(AttackDice.SignatureRoll)));
            }
            if (!found) Plugin.Log.LogError("[Relic] the roll for a signature that stays charged was not found");
        }

        private static float Roll()
        {
            if (_given == null) _rolled = UnityEngine.Random.value;
            return _given ?? _rolled!.Value;
        }
    }
}
