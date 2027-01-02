using System;
using System.Linq;
using BepInEx.Configuration;
using UnityEngine;

namespace WolMultiplayer.Network
{
    // Wizard-config (loadout) sync - PlayerConfig 0x0D.
    //
    // Every player owns the loadout of their own wizard; the host stays authoritative for
    // gameplay. Changes are found by comparing the own wizard with what was last sent, which
    // catches every way a loadout can change (arcana selector, wardrobe, relic chest, pickups)
    // without patching each one. Received configs are kept per slot: SessionLoadout starts remote
    // wizards from them, and Update keeps reconciling wizards that differ.
    [ModFeature]
    public static class PlayerConfigSync
    {
        private const float UpdateSec = 0.25f;
        // Also the time a relayed pickup may be ahead of the owner's next config.
        private const float RetrySec = 1f;
        private const int MaxAttempts = 3;
        private const string DefaultOutfit = "Hope";

        private sealed class Remote
        {
            public PlayerConfig? Config;
            public readonly LoadoutTurn<PlayerConfig> Turn = new LoadoutTurn<PlayerConfig>(); // those that came after it and are not put on yet
            public PlayerConfig? Newest => Turn.Waits ? Turn.Newest : Config;
            public Player? Wizard;      // the one the two fields below are about
            public float NextApply;
            public int Attempts;
            public float PaysSince; // PaysFirst, 0 = no
        }

        private static readonly Remote[] _remotes = NewRemotes();
        private static PlayerConfig? _sent;
        private static byte _number; // of the last one sent
        private static bool _again;  // see TellAgain
        private static float _nextUpdate;

        // The wizard, or what it made, went with its floor, and nobody asks for it again. Named here it would stay in memory with all that hangs on it.
        private static void ForgetGone()
        {
            foreach (var remote in _remotes)
                if (remote.Wizard == null) remote.Wizard = null; // Unity's null: a wizard that is gone
        }

        private static Remote[] NewRemotes()
        {
            var all = new Remote[NetManager.MaxSlots];
            for (int i = 0; i < all.Length; i++) all[i] = new Remote();
            return all;
        }

        private static void Init(ConfigFile cfg)
        {
            NetManager.Handle(MsgType.PlayerConfig, (_, data) => OnReceived(data));
            Pump.Add(105, "loadouts in turn", WearInTurn);
            NetManager.Handle(MsgType.OutfitRefused, (_, data) => OnRefused(OutfitRefused.Read(data)));
        }

        // Whoever puts on another arcana may use it at once, also in a fight: the panel with the spare one closes with the swap. Until the others know,
        // that press casts the old one there, on the host too. The look at the own wizard comes only four times a second.
        private static void Patch(HarmonyLib.Harmony h) =>
            h.Patch(HarmonyLib.AccessTools.DeclaredMethod(typeof(Player), nameof(Player.AssignSkillSlot)),
                postfix: new HarmonyLib.HarmonyMethod(typeof(PlayerConfigSync), nameof(PutOn)));

        private static void PutOn(Player __instance)
        {
            if (NetManager.IsConnected && __instance.playerID == NetManager.OwnSlot) Hurry();
        }

        // From NetManager.Disconnect.
        public static void Reset()
        {
            _sent = null;
            _again = false;
            _castFrame = -1;
            _castWith = 0;
            _nextUpdate = 0f; // the first press of the next session tells the loadout first, as at the start of the game
            for (int i = 0; i < _remotes.Length; i++) Forget(i);
        }

        private static void OnPlaceFreed(int slot) => Forget(slot);

        // The wizard of this slot is gone for good; its next owner starts from defaults.
        internal static void Forget(int slot)
        {
            _remotes[slot] = new Remote();
            GuestClaims.Forget(slot);
            BuyerPlatinum.Forget(slot);
        }

        /// <summary>Host: the tailor has been paid for this wizard. Its player says the same with the next config. If the connection ends before that,
        /// the price is gone all the same, so the work must be there too.</summary>
        internal static void TailorPaid(int slot)
        {
            var remote = _remotes[slot];
            if (remote.Config == null) return;
            remote.Config.OutfitUpgraded = remote.Newest!.OutfitUpgraded = true;
            remote.NextApply = 0f;
            remote.Attempts = 0;
            Hurry();
        }

        // Host: the wizard wears what its player has last sent. The own one always does.
        internal static bool IsApplied(int slot, Player wizard) =>
            slot == SessionLoadout.OwnSlot || (_remotes[slot].Config != null && !_remotes[slot].Turn.Waits && Matches(wizard, _remotes[slot].Config!));

        // The cleaned name of another player; empty until their config has arrived.
        internal static string NameOf(int slot) => _remotes[slot].Config?.DisplayName ?? "";

        // Main thread. A malformed payload throws and is dropped by the dispatcher.
        public static void OnReceived(byte[] data)
        {
            var config = PlayerConfig.Parse(data);
            if (config.Slot >= NetManager.MaxSlots || config.Slot == NetManager.OwnSlot) return;
            var remote = _remotes[config.Slot];
            config.DisplayName = PlayerNames.Clean(config.DisplayName);
            config.Outfit = KnownOutfit(config.Outfit);
            config.Powers = OwnOutfit.Checked(config.Outfit, config.Powers);
            config.Relic = config.Relic.Length > 0 ? KnownRelic(config.Relic)
                         : remote.Newest != null ? remote.Newest.Relic : "";
            if (remote.Config == null || remote.Turn.Comes(config, config.After, NowMs)) Wear(remote, config);
        }

        private static int NowMs => (int)(Time.unscaledTime * 1000f);

        private static void Wear(Remote remote, PlayerConfig config)
        {
            remote.Config = config;
            remote.NextApply = 0f;
            remote.Attempts = 0;
            Hurry();
        }

        // Before the wizards are given their next presses (110): the update of each has just seen the last one.
        private static void WearInTurn()
        {
            var players = GameController.playerScripts;
            if (!NetManager.IsConnected || players == null) return;
            for (int slot = 0; slot < _remotes.Length && slot < players.Length; slot++)
            {
                if (slot == SessionLoadout.OwnSlot) continue;
                var remote = _remotes[slot];
                remote.Turn.Sees(NetManager.SawPressesTo(slot));
                if (!remote.Turn.Next(NowMs, out var config)) continue;
                Wear(remote, config);
                Reconcile(remote, players[slot], Time.unscaledTime); // the press after it may be the next one
            }
        }

        // Guest: the host does not believe this work on the own outfit (GuestClaims).
        private static void OnRefused(OutfitRefused refused)
        {
            var own = SessionLoadout.OwnWizard();
            if (own == null) return; // gone, not just loading: it is the same wizard on every floor, and a new one has no such work
            bool upgraded = OutfitUpgrade.On(own), altered = OutfitAlteration.On(own);
            if (!refused.TakeOff(own.outfitID, ref upgraded, ref altered)) return;
            // Either one puts the outfit on again, which undoes the other too. The tailor's work comes off first and on last:
            // it leaves its powers behind when the outfit is changed under it.
            OutfitUpgrade.Set(own, false);
            OutfitAlteration.Set(own, altered);
            OutfitUpgrade.Set(own, upgraded);
        }

        // Host: the newcomer missed everything that was sent before it had a slot.
        private static void OnPeerJoined(int slot)
        {
            if (_sent != null) NetManager.SendToSlot(slot, MsgType.PlayerConfig, _sent.Serialize());
            for (int i = 0; i < _remotes.Length; i++)
            {
                var config = _remotes[i].Newest;
                if (i != slot && config != null)
                    NetManager.SendToSlot(slot, MsgType.PlayerConfig, config.Serialize());
            }
        }

        /// <summary>Whose powers the outfit of another player's wizard has (OutfitPowers), "" also as long as nothing has come.</summary>
        internal static string PowersOf(int slot) => _remotes[slot].Config?.Powers ?? "";

        // What Player.Start should read for a remote wizard.
        internal static PlayerData StartDataOf(int slot)
        {
            var data = new PlayerData();
            var config = _remotes[slot].Config;
            if (config == null) return data;
            data.outfitName = config.Outfit;
            data.signatureSkillIndex = -1;
            for (int i = 0; i < PlayerConfig.SkillSlots; i++)
            {
                data.skills[i] = config.Arcana[i].Id;
                if (config.Arcana[i].Signature) data.signatureSkillIndex = i;
            }
            if (config.Relic.Length > 0) data.designatedItemName = config.Relic;
            return data;
        }

        /// <summary>The own wizard has changed: tell the others on the next frame, before its next arcana is used.</summary>
        internal static void Hurry() => _nextUpdate = 0f;

        /// <summary>The host may have put the last one aside (PlayerConfig.IsNews): the own loadout is told once more, with a new number, before the next press.</summary>
        internal static void TellAgain()
        {
            _again = true;
            Hurry();
        }

        /// <summary>The number of the loadout with which the own wizard presses now. One that has just changed is told first.</summary>
        internal static byte NumberForPress() => _castFrame == Time.frameCount ? _castWith : NumberNow();

        // An arcana that strikes as it begins can be swapped in that same frame, before the press is sent: the press said the new loadout, and every other screen cast the new arcana with it.
        private static int _castFrame = -1;
        private static byte _castWith;

        /// <summary>The own wizard begins a cast: the press of this frame was made with what it wears now.</summary>
        internal static void OwnCasts()
        {
            if (!NetManager.IsConnected || _castFrame == Time.frameCount) return;
            _castWith = NumberNow();
            _castFrame = Time.frameCount;
        }

        private static byte NumberNow()
        {
            if (_nextUpdate == 0f) SendOwn();
            return _sent?.Number ?? 0;
        }

        /// <summary>The number of the last loadout that has arrived of this player, 0 = none. It is put on before the wizard sees its next press.</summary>
        internal static byte NumberOf(int slot) => _remotes[slot].Config?.Number ?? 0;

        // Every frame, both sides.
        public static void Update()
        {
            float now = Time.unscaledTime;
            if (now < _nextUpdate || !NetManager.IsConnected) return;
            _nextUpdate = now + UpdateSec;
            SendOwn();
            var players = GameController.playerScripts;
            if (players == null) return;
            for (int slot = 0; slot < _remotes.Length && slot < players.Length; slot++)
            {
                if (slot == SessionLoadout.OwnSlot) continue;
                if (NetManager.IsHost) GuestClaims.Look(slot);
                Reconcile(_remotes[slot], players[slot], now);
            }
        }

        private static void SendOwn()
        {
            var own = SessionLoadout.OwnWizard();
            PlayerConfig config;
            if (own != null) config = ConfigOf(own);
            else if (_sent == null && SessionLoadout.Solo != null) config = ConfigOf(SessionLoadout.Solo);
            else return; // between scenes: the last one still holds
            config.DisplayName = PlayerNames.Own();
            if (!PlayerConfig.IsNews(_sent, config, _again)) return;
            _again = false;
            _number = Numbers.InAByte(_number + 1);
            config.Number = _number;
            config.After = NetManager.LastInputSeq;
            _sent = config;
            NetManager.SendMsg(MsgType.PlayerConfig, config.Serialize());
            Plugin.Log.LogInfo($"[Config] Sent P{config.Slot}: {config}");
        }

        private const float PaysWithinSec = 1f; // the two messages are a few hundredths of a second apart

        // It lies here and has the relic that pays for a new life with its arcana. On its own screen it is up already and they are gone, but that it is up comes with another message.
        // With the new loadout on first the relic found nothing to pay with, and its sound and the notice stayed away (spectate-2p 2026-12-31_15-33-56, 106.9 s).
        private static bool PaysFirst(Remote remote, Player wizard, float now)
        {
            if (!wizard.IsDead || !wizard.inventory.itemDict.TryGetValue(ResurrectArcanaLoss.staticID, out Item relic) || !(relic is ResurrectItem pays) || !pays.IsAvailable)
            {
                remote.PaysSince = 0f;
                return false;
            }
            if (remote.PaysSince == 0f) remote.PaysSince = now;
            return now - remote.PaysSince < PaysWithinSec;
        }

        private static void Reconcile(Remote remote, Player wizard, float now)
        {
            var config = remote.Config;
            if (config == null || !SessionLoadout.HasStarted(wizard)) return;
            if (remote.Wizard != wizard)
            {
                remote.Wizard = wizard;
                remote.NextApply = 0f;
                remote.Attempts = 0;
            }
            if (Matches(wizard, config))
            {
                remote.Attempts = 0;
                remote.NextApply = now + RetrySec;
                return;
            }
            if (remote.Attempts >= MaxAttempts || now < remote.NextApply || PaysFirst(remote, wizard, now)) return;

            remote.NextApply = now + RetrySec;
            string? error = null;
            try { Apply(wizard, config); }
            catch (Exception e) { error = e.ToString(); }
            if (error == null && Matches(wizard, config))
            {
                Plugin.Log.LogInfo($"[Config] Applied P{config.Slot}: {ThrottledLog.Printable(config.ToString(), 200)}");
                return;
            }
            if (++remote.Attempts == MaxAttempts)
                Plugin.Log.LogWarning($"[Config] P{config.Slot} could not be given {ThrottledLog.Printable(config.ToString(), 200)}, it has {ConfigOf(wizard)}. {error}");
        }

        private static bool Matches(Player p, PlayerConfig config)
        {
            if (!DragonGrades.HasThem(p, config.Dragons) || p.outfitID != config.Outfit || OwnOutfit.PowersOf(p) != config.Powers || OutfitUpgrade.On(p) != config.OutfitUpgraded || OutfitAlteration.On(p) != config.OutfitAltered || !RelicMatches(p, config)) return false;
            for (int i = 0; i < PlayerConfig.SkillSlots; i++)
                if (!Is(p.assignedSkills[i], config.Arcana[i])) return false;
            return Is(p.stockSkill, config.Stock);
        }

        internal static RunArcana ArcanaOf(Player.SkillState? skill) => skill == null
            ? new RunArcana { Id = "" }
            : new RunArcana { Id = skill.skillID, Signature = skill.isSignature, Upgraded = IsUpgraded(skill) };

        /// <summary>
        /// Chaos arcana are as strong as they get from the start, and upgrading one does nothing. It is asked for all the
        /// same, for the signature of the solo loadout.
        /// </summary>
        internal static bool IsAlwaysStrong(Player.SkillState skill) => skill.empoweredStat.BaseValue;

        internal static bool Is(Player.SkillState? skill, RunArcana wanted)
        {
            var has = ArcanaOf(skill);
            if (skill != null && IsAlwaysStrong(skill)) has.Upgraded = wanted.Upgraded;
            return has.Equals(wanted);
        }

        // Relics and arcana that upgrade others for a while have modifiers of their own.
        private static bool IsUpgraded(Player.SkillState skill) =>
            skill.empoweredStat.GetModIndex(EmpowerStatMods.DefaultEmpowerMod.ID) >= 0;

        private static void SetUpgraded(Player.SkillState? skill, RunArcana want)
        {
            if (skill != null && IsUpgraded(skill) != want.Upgraded)
                skill.SetEmpowered(want.Upgraded, EmpowerStatMods.DefaultEmpowerMod);
        }

        internal static void GiveArcana(Player p, RunArcana[] slots, RunArcana stock)
        {
            foreach (var old in p.assignedSkills.Concat(new[] { p.stockSkill }))
            {
                if (old == null || old.skillID == stock.Id || slots.Any(a => a.Id == old.skillID)) continue;
                old.isSignature = false;
                old.SetEmpowered(false, EmpowerStatMods.DefaultEmpowerMod);
                // As Player.RemoveSkill: a relic takes back what it gave to this one. On the screen of its player the game has said so.
                p.skillRemoveEventHandlers?.Invoke(old);
            }
            // The spare one first, as when a player swaps it for another (EquipMenu.HandleQuickSwap). The relics that count all seven do it
            // whenever a slot is assigned: with the old spare one still there, the one that went into the slot counted twice.
            bool untold = ArcanaOf(p.stockSkill).Id != stock.Id;
            p.stockSkill = p.skillsDict.TryGetValue(stock.Id, out var spare) ? spare : null;
            if (p.stockSkill != null) p.stockSkill.isSignature = stock.Signature;
            SetUpgraded(p.stockSkill, stock);
            for (int i = 0; i < slots.Length; i++)
            {
                var has = ArcanaOf(p.assignedSkills[i]);
                bool other = has.Id != slots[i].Id || has.Signature != slots[i].Signature;
                if (other) p.AssignSkillSlot(i, slots[i].Id, setSignature: true, signatureStatus: slots[i].Signature);
                SetUpgraded(p.assignedSkills[i], slots[i]); // AssignSkillSlot only knows about signatures
                untold &= !other;
            }
            // Nothing in the game tells these relics that only the spare one is new. The basic arcana, assigned again, does.
            if (untold && slots[0].Id.Length > 0)
            {
                p.AssignSkillSlot(0, slots[0].Id, setSignature: true, signatureStatus: slots[0].Signature);
                SetUpgraded(p.assignedSkills[0], slots[0]);
            }
            // The arcana icons don't follow. Only the own wizard has a lower HUD (OwnHud).
            if (p.lowerHUD != null && p.lowerHUD.cooldownUI != null) p.lowerHUD.cooldownUI.RefreshEntries();
        }

        // Nobody carries a relic in the arena.
        private static bool RelicMatches(Player p, PlayerConfig config) =>
            config.Relic.Length == 0 || Globals.IsPvPScene || p.designatedItemID == config.Relic;

        private static void Apply(Player p, PlayerConfig config)
        {
            if (p.outfitID != config.Outfit) p.EquipOutfit(config.Outfit);
            else if (OwnOutfit.PowersOf(p) != config.Powers) OwnOutfit.PutOnAnew(p);
            OutfitAlteration.Set(p, config.OutfitAltered);
            OutfitUpgrade.Set(p, config.OutfitUpgraded);
            GiveArcana(p, config.Arcana, config.Stock);
            DragonGrades.Give(p, config.Dragons);
            if (!RelicMatches(p, config))
            {
                // As the relic chest does it (RelicChestUI.AssignPlayerItem).
                p.inventory.RemoveItem(p.designatedItemID, false, false);
                p.GiveDesignatedItem(config.Relic);
            }
        }

        internal static PlayerConfig ConfigOf(Player p)
        {
            var config = new PlayerConfig
            {
                Slot = (byte)p.playerID,
                Outfit = KnownOutfit(p.outfitID),
                Powers = OwnOutfit.PowersOf(p),
                Dragons = DragonGrades.TakenBy(p),
                OutfitUpgraded = OutfitUpgrade.On(p),
                OutfitAltered = OutfitAlteration.On(p),
                Relic = SessionLoadout.HasRelic(p) ? p.designatedItemID
                      : p.playerID == SessionLoadout.OwnSlot && SessionLoadout.Solo != null
                          ? KnownRelic(SessionLoadout.Solo.designatedItemName) : "",
            };
            for (int i = 0; i < PlayerConfig.SkillSlots; i++) config.Arcana[i] = ArcanaOf(p.assignedSkills[i]);
            config.Stock = ArcanaOf(p.stockSkill);
            return config;
        }

        private static PlayerConfig ConfigOf(PlayerData solo)
        {
            var config = new PlayerConfig
            {
                Slot = (byte)SessionLoadout.OwnSlot,
                Outfit = KnownOutfit(solo.outfitName),
                Relic = KnownRelic(solo.designatedItemName),
            };
            for (int i = 0; i < PlayerConfig.SkillSlots && i < solo.skills.Length; i++)
            {
                bool signature = i == solo.signatureSkillIndex;
                config.Arcana[i] = new RunArcana { Id = solo.skills[i] ?? "", Signature = signature, Upgraded = signature };
            }
            return config;
        }

        // The two below follow Player.EquipOutfit and Player.GiveDesignatedItem.
        private static string KnownOutfit(string id) =>
            !string.IsNullOrEmpty(id) && id != "default" && (Outfit.OutfitExists(id) || id == Outfit.normalID) ? id : DefaultOutfit;

        private static string KnownRelic(string id) =>
            !string.IsNullOrEmpty(id) && LootManager.completeItemDict.TryGetValue(id, out var item) && !item.isCursed
                ? id : Globals.startingItemID;
    }
}
