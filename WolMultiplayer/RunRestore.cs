using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Whoever joins or comes back in the middle of a run gets the run as it is: the party's gold
    // and, for every wizard, arcana with their upgrades, relics and what these have collected, and
    // how far an outfit has grown.
    // Health and signature charge come with every PlayerState; outfit, name and starting loadout
    // with PlayerConfig.
    //
    // The host sends RunState once its floor stands still, and again on every further floor or when
    // one of its wizards is gone, until the guest says that it has taken it over. The guest does
    // so when it stands on that floor with all the wizards; loot and purchases that arrive after
    // RunState wait until then.
    //
    // A returning guest starts with the loadout of its save. Until it has taken over the run, the
    // host keeps its PlayerConfig back, or the arcana found in the run would be lost.
    [ModFeature]
    internal static class RunRestore
    {
        private const float HostWaitSec = 3f;   // for wizards that are being created or dressed
        private const float RelicCheckSec = 0.25f;
        private const float RelicsAgainSec = 5f; // after a level load, where some relics pick others at random
        private const float GuestWaitSec = 15f; // on the right floor, for the last wizard to appear

        // host, by slot
        private static readonly bool[] _owed = new bool[NetManager.MaxSlots];
        private static readonly bool[] _returning = new bool[NetManager.MaxSlots];
        private static readonly byte[]?[] _keptBack = new byte[NetManager.MaxSlots][]; // PlayerConfig
        private static readonly float[] _waitUntil = new float[NetManager.MaxSlots]; // unscaled time, 0 = not waiting
        private static readonly RunState?[] _sent = new RunState?[NetManager.MaxSlots];
        private static ushort _floor;

        private static readonly string?[] _relicsSent = new string[NetManager.MaxSlots];
        private static float _relicsAgainAt, _nextRelicCheck; // unscaled time, 0 = done
        private const float OwnLookSec = 1f;
        private static readonly RunWizard?[] _hosts = new RunWizard[NetManager.MaxSlots]; // guest: the last list of each wizard that was put on
        private static readonly ToldAgain _ownLists = new ToldAgain(); // guest: since when each wizard's own has been as it is
        private static float _nextOwnLook;

        // guest
        private static readonly RunWizard?[] _relics = new RunWizard[NetManager.MaxSlots];
        // Relics are put on one after the other, and not all in one picture: the first fifteen of three wizards took 125 ms of work on a guest (moments-random-fight
        // 2026-12-30_06-19-51, 29.8 s), for what is worn the first time is made and loaded then.
        private const double RelicShareMs = 20;
        private static readonly WorkShare _share = new WorkShare(RelicShareMs);
        private static readonly HashSet<string>?[] _putOn = new HashSet<string>[NetManager.MaxSlots]; // by slot, of a list that is not all put on: what of it is
        private static RunState? _received;
        private static float _waitedSec;
        private static readonly List<byte[]> _laterPickups = new List<byte[]>();

        private static bool _quiet;   // relics are put on or taken off without their one-time effects
        private static bool _putting; // ... and without replacing others

#if DEBUG
        internal static int TestRelicMs;           // so long each relic takes besides
        internal static int MostRelicsInOnePicture; // since a test set it to 0
#endif

        /// <summary>Guest: the run is here but not taken over yet.</summary>
        internal static bool Waiting => _received != null;

        /// <summary>Host: true while this guest does not know yet what its kept wizard carries.</summary>
        internal static bool KeepBack(int slot, byte[] config)
        {
            if (NetManager.HasUnseenLeave(slot) && WizardOf(slot) != null) _returning[slot] = true;
            if (_returning[slot]) _keptBack[slot] = config;
            return _returning[slot];
        }

        private static void Init(BepInEx.Configuration.ConfigFile cfg)
        {
            NetManager.Handle(MsgType.RunStateTaken, OnTaken);
            Pump.Add(490, "take over the run", () => GuestTick()); // before the loot events
            NetManager.Handle(MsgType.RelicSpent, OnRelicSpent);
            Pump.Add(515, "relics of the others", () => ApplyRelics()); // after the loot events
            Pump.Add(516, "relics as on the host", () => KeepToTheList());
            Pump.Add(805, "send the run", () => HostTick());
            Pump.Add(299, "send new relics", () => SendIfChanged()); // before the player stream
            Pump.Add(806, "send changed relics", () => SendRelics());
        }

        private static void Patch(Harmony h)
        {
            h.Patch(AccessTools.Method(typeof(Player), nameof(Player.Start)),
                prefix: new HarmonyMethod(typeof(RunRestore), nameof(StartPrefix)),
                finalizer: new HarmonyMethod(typeof(RunRestore), nameof(StartFinalizer)));

            var loud = new HarmonyMethod(typeof(RunRestore), nameof(UnlessQuiet));
            foreach (string drop in new[] { nameof(LootManager.DropGold), nameof(LootManager.DropHealth), nameof(LootManager.DropItem) })
                h.Patch(AccessTools.Method(typeof(LootManager), drop), prefix: loud);
            h.Patch(AccessTools.Method(typeof(Health), nameof(Health.RestoreHealth)), prefix: loud);
            h.Patch(AccessTools.Method(typeof(Health), nameof(Health.TakeDamage)), prefix: loud);

            h.Patch(AccessTools.Method(typeof(Inventory), nameof(Inventory.RemoveItem)),
                postfix: new HarmonyMethod(typeof(RunRestore), nameof(RemovePostfix)));
            h.Patch(AccessTools.Method(typeof(EmpowerArcanaOnStageLoad), nameof(EmpowerArcanaOnStageLoad.OnLevelLoad)),
                prefix: new HarmonyMethod(typeof(RunRestore), nameof(HostPicks)));
            h.Patch(AccessTools.Method(typeof(LootManager), nameof(LootManager.GetAvailableItemID)),
                prefix: new HarmonyMethod(typeof(RunRestore), nameof(NoNewRelic)));
            h.Patch(AccessTools.Method(typeof(ReplaceNonCursedRelics), nameof(ReplaceNonCursedRelics.ReplaceItems)),
                prefix: new HarmonyMethod(typeof(RunRestore), nameof(ReplacePrefix)), finalizer: new HarmonyMethod(typeof(RunRestore), nameof(ReplaceOver)));
            h.Patch(AccessTools.Method(typeof(CurseEveryFloor), nameof(CurseEveryFloor.AddCursedItem)),
                prefix: new HarmonyMethod(typeof(RunRestore), nameof(HostPicks)));
            foreach (var clear in AccessTools.GetDeclaredMethods(typeof(Inventory)))
                if (clear.Name == "ClearInventory")
                    h.Patch(clear, prefix: new HarmonyMethod(typeof(RunRestore), nameof(UnlessPutting)));
        }

        private static IEnumerable<Action> PatchParts(Harmony h)
        {
            var changed = new HarmonyMethod(typeof(RunRestore), nameof(InventoryChanged));
            yield return () => h.Patch(AccessTools.Method(typeof(Inventory), nameof(Inventory.AddItem), new[] { typeof(Item), typeof(bool), typeof(bool) }), postfix: changed);
            yield return () => h.Patch(AccessTools.Method(typeof(Inventory), nameof(Inventory.RemoveItem)), postfix: changed);
            yield return () =>
            {
                foreach (var clear in AccessTools.GetDeclaredMethods(typeof(Inventory)))
                    if (clear.Name == "ClearInventory") h.Patch(clear, postfix: changed);
            };
        }

        private static bool UnlessQuiet() => !_quiet;
        private static bool UnlessPutting() => !_putting;

        // The guest keeps the arcana of the last level until the host's list names the new one.
        private static bool HostPicks() => !NetManager.IsConnected || NetManager.IsHost;

        private static bool NoNewRelic(ref string __result)
        {
            bool none = _putting || _replacing;
            if (none) __result = "";
            return !none;
        }

        // Two relics give others, picked at random: ReplaceNonCursedRelics for each that is not cursed, CurseEveryFloor on each floor. A guest picked its own,
        // put them on and announced them, and up to a quarter of a second later the host's list gave it others (playthrough and relic sweep of
        // 2026-12-28: "Relics of P1: /ArmorUpDamageDown becomes /BuyWithPlat"). Now it picks none: they come with the list, and so does the announcement.
        private static bool _replacing;
        private static readonly bool[] _replaced = new bool[NetManager.MaxSlots]; // guest: what the list brings this wizard is to be announced

        private static void ReplacePrefix(Item __instance)
        {
            if (HostPicks()) return;
            _replacing = true;
            if (!_putting && __instance.parentEntity is Player wizard) _replaced[wizard.playerID] = true;
        }

        private static void ReplaceOver() => _replacing = false; // also after an error

        private static void OnSessionEnd()
        {
            Array.Clear(_owed, 0, _owed.Length);
            Array.Clear(_returning, 0, _returning.Length);
            Array.Clear(_keptBack, 0, _keptBack.Length);
            Array.Clear(_relicsSent, 0, _relicsSent.Length);
            Array.Clear(_hosts, 0, _hosts.Length);
            _ownLists.Clear();
            _nextOwnLook = 0f;
            Array.Clear(_relics, 0, _relics.Length);
            Array.Clear(_putOn, 0, _putOn.Length);
            Array.Clear(_replaced, 0, _replaced.Length);
            _changed = false;
            _replacing = false;
            _received = null;
            _laterPickups.Clear();
        }

        private static void OnSceneLoaded(string scene)
        {
            _floor++;
            _relicsAgainAt = Time.unscaledTime + RelicsAgainSec;
        }

        private static bool FloorStands(string scene) =>
            scene != "TitleScreen" && scene != "InitialLoad" && !LoadingScreen.loading && !LayoutGenerator.isGenerating;

        private static Player? WizardOf(int slot)
        {
            Player[] all = GameController.playerScripts;
            return all != null && slot < all.Length && all[slot] != null ? all[slot] : null;
        }

        // -- Host -------------------------------------------------------------------------------

        private static void OnPeerLeft(int slot)
        {
            _owed[slot] = false;
            _returning[slot] = WizardOf(slot) != null;
        }

        // The last list of the one who left: for the next wizard here it is somebody else's. Host and guests together, or the host would keep a list for told.
        private static void OnPlaceFreed(int slot)
        {
            _relicsSent[slot] = null;
            _relics[slot] = _hosts[slot] = null;
            _putOn[slot] = null; // or the newcomer's own list would go on where that one stopped
            _replaced[slot] = false;
        }

        private static void OnPeerJoined(int slot)
        {
            // Who joins in the lobby starts the run with everybody else.
            string scene = SceneManager.GetActiveScene().name;
            _owed[slot] = scene != "TitleScreen" && scene != "InitialLoad";
            _waitUntil[slot] = 0f;
            _sent[slot] = null;
        }

        private static void OnTaken(int sender, byte[] data)
        {
            if (data.Length != 2 || BitConverter.ToUInt16(data, 0) != _floor) return; // a newer one is on its way
            if (_owed[sender])
            {
                SceneLook.Together(() =>
                {
                    EnemyStatusSync.TellOfRunning(sender); // after its relics, which can change how long one lasts
                    ArcanaRest.Tell(sender);
                    StandingThings.Tell(sender);
                });
            }
            _owed[sender] = false;
            _returning[sender] = false;
            _keptBack[sender] = null;
            RandomBuildSync.IsBack(sender);
            // What lasts and is told as it begins: who has just come never heard of it.
            MimicShake.TellOfRunning(sender);
            HealthReturns.TellOfRunning(sender);
            Plugin.Log.LogInfo($"[Run] Slot {sender} has taken over the run");
        }

        private static void HostTick()
        {
            if (!NetManager.IsHost) return;
            for (int slot = 1; slot < NetManager.MaxSlots; slot++)
                if (_returning[slot] && WizardOf(slot) == null) StartAnew(slot);
            string scene = ActiveScene.Name;
            if (!FloorStands(scene)) return;
            for (int slot = 1; slot < NetManager.MaxSlots; slot++)
            {
                if (!_owed[slot] || StillTrue(_sent[slot])) continue;
                if (_waitUntil[slot] == 0f) _waitUntil[slot] = Time.unscaledTime + HostWaitSec;
                if (Time.unscaledTime < _waitUntil[slot] && !EveryoneDressed(slot)) continue;
                _waitUntil[slot] = 0f;
                RunState state = CollectAtOneLook(scene, slot);
                _sent[slot] = state;
                NetManager.SendToSlot(slot, MsgType.LootEvent, state.Serialize());
                Plugin.Log.LogInfo($"[Run] Sent to slot {slot}: {Describe(state)}");
            }
        }

        // The guest would wait in vain for a wizard whose player has left meanwhile.
        private static bool StillTrue(RunState? sent) =>
            sent != null && sent.Floor == _floor && sent.Wizards.All(w => WizardOf(w.Slot) != null);

        // The kept wizard is gone, for instance because the run has ended.
        private static void StartAnew(int slot)
        {
            _returning[slot] = false;
            byte[]? config = _keptBack[slot];
            _keptBack[slot] = null;
            if (config == null || !NetManager.IsSlotConnected(slot)) return;
            config = GuestClaims.Correct(slot, config);
            PlayerConfigSync.OnReceived(config);
            NetManager.SendToAllExcept(NetManager.ConnIdOfSlot(slot), MsgType.PlayerConfig, config);
        }

        // Somebody who is new brings the loadout along; for them there is nothing to restore.
        private static bool Included(Player? wizard, int receiver) =>
            SessionLoadout.HasStarted(wizard) && (wizard!.playerID != receiver || _returning[receiver]);

        private static bool EveryoneDressed(int receiver)
        {
            for (int slot = 0; slot < NetManager.MaxSlots; slot++)
            {
                Player? wizard = WizardOf(slot);
                if (wizard == null || (slot == receiver && !_returning[slot])) continue;
                if (!SessionLoadout.HasStarted(wizard) || !PlayerConfigSync.IsApplied(slot, wizard)) return false;
            }
            return true;
        }

        // Apart: HostTick runs in every frame, and a method with lambdas makes garbage as soon as it is entered.
        private static RunState CollectAtOneLook(string scene, int receiver)
        {
            RunState state = null!;
            SceneLook.Together(() => state = Collect(scene, receiver)); // whom the doctor and the banker have served is asked for each wizard
            return state;
        }

        private static RunState Collect(string scene, int receiver)
        {
            var state = new RunState
            {
                Floor = _floor, Scene = scene,
                Gold = Player.goldWallet != null ? Player.goldWallet.balance : 0,
                Debt = Player.goldDebtWallet != null ? Player.goldDebtWallet.balance : 0,
                LevelGold = GameController.levelGold, TotalGold = GameController.totalGold,
            };
            for (int slot = 0; slot < NetManager.MaxSlots; slot++)
            {
                Player? wizard = WizardOf(slot);
                if (Included(wizard, receiver)) state.Wizards.Add(Collect(wizard!));
                if (SessionLoadout.HasStarted(wizard)) ArcanaMemory.Collect(wizard!, state.Memories);
            }
            return state;
        }

#if DEBUG
        /// <summary>For tests: the run as this screen has it, with every wizard.</summary>
        internal static RunState Current() => Collect(SceneManager.GetActiveScene().name, receiver: -1);
#endif

        private static RunWizard Collect(Player wizard)
        {
            var w = new RunWizard { Slot = (byte)wizard.playerID, MaxHealth = MaxHealthOf(wizard), OutfitUpgraded = OutfitUpgrade.On(wizard),
                OutfitAltered = OutfitAlteration.On(wizard),
                OutfitLevel = OwnOutfit.LevelOf(wizard), Served = FloorLootSync.WhoServed(wizard), Stock = PlayerConfigSync.ArcanaOf(wizard.stockSkill) };
            for (int i = 0; i < w.Arcana.Length; i++) w.Arcana[i] = PlayerConfigSync.ArcanaOf(wizard.assignedSkills[i]);
            AddRelics(w, wizard);
            return w;
        }

        private static void AddRelics(RunWizard w, Player wizard)
        {
            foreach (Item relic in wizard.inventory.itemDict.Values)
            {
                Add(w, relic, "");
                Inventory? parts = PartsOf(relic);
                if (parts == null) continue;
                foreach (Item part in parts.itemDict.Values) Add(w, part, relic.ID);
            }
        }

        private static void Add(RunWizard w, Item relic, string group) =>
            w.Relics.Add(new RunRelic { Id = relic.ID, Group = group, Memory = RelicMemory.Of(relic, w.Slot) });

        private static ushort MaxHealthOf(Player wizard) =>
            (ushort)WireFit.Within("full health of a wizard", wizard.health.healthStat.ModifiedValue, 0f, ushort.MaxValue);

        internal static Inventory? PartsOf(Item relic) => relic is GroupItem
            ? ((GroupItem)relic).itemInven : null;

        // -- Guest ------------------------------------------------------------------------------

        // From PickupSyncPatch, in order with the other loot events.
        internal static void Receive(byte[] data)
        {
            if (NetManager.IsHost) return;
            _received = RunState.Deserialize(data, NetManager.MaxSlots);
            Array.Clear(_relics, 0, _relics.Length);
            Array.Clear(_putOn, 0, _putOn.Length);
            Array.Clear(_hosts, 0, _hosts.Length);
            _waitedSec = 0f;
            _laterPickups.Clear();
        }

        /// <summary>True if the pickup of an arcana has to wait for the run.</summary>
        internal static bool Postpone(byte[] pickup)
        {
            if (Waiting) _laterPickups.Add(pickup);
            return Waiting;
        }

        private static void GuestTick()
        {
            RunState? state = _received;
            if (state == null || ActiveScene.Name != state.Scene || !FloorStands(state.Scene)) return;
            _waitedSec += Time.unscaledDeltaTime;
            bool everyoneHere = SessionLoadout.OwnWizard() != null
                && state.Wizards.All(w => SessionLoadout.HasStarted(WizardOf(w.Slot)));
            if (!everyoneHere)
            {
                if (_waitedSec < GuestWaitSec) return;
                Plugin.Log.LogWarning("[Run] Taking over the run although a wizard is missing");
            }

            SetGold(state); // some relics look at it when they are put on
            foreach (RunWizard w in state.Wizards)
            {
                Player? wizard = WizardOf(w.Slot);
                if (!SessionLoadout.HasStarted(wizard)) continue;
                // In the hub the own arcana come from the own save and are written back to it. The host may
                // still have those from before the connection was lost.
                bool ownInHub = w.Slot == SessionLoadout.OwnSlot && (state.Scene == "PlayerRoom" || state.Scene == "Hub");
                if (w.Slot == SessionLoadout.OwnSlot) FloorLootSync.WereServed(w.Served);
                try { Restore(wizard!, w, relicsOnly: ownInHub); }
                catch (Exception e) { Plugin.Log.LogError($"[Run] P{w.Slot} is not complete: {e}"); }
                _hosts[w.Slot] = w;
                int max = MaxHealthOf(wizard!);
                if (max != w.MaxHealth) Plugin.Log.LogWarning($"[Run] P{w.Slot} has {max} maximum health, {w.MaxHealth} on the host");
            }
            for (int slot = 0; slot < NetManager.MaxSlots; slot++)
                if (SessionLoadout.HasStarted(WizardOf(slot))) ArcanaMemory.Restore(WizardOf(slot)!, state.Memories);
            SetGold(state);
            Plugin.Log.LogInfo($"[Run] Taken over: {Describe(state)}");

            _received = null;
            foreach (byte[] pickup in _laterPickups) PickupSyncPatch.ApplySkillPickup(pickup);
            _laterPickups.Clear();
            // Before the next PlayerConfig, which the host listens to from then on.
            NetManager.SendMsg(MsgType.RunStateTaken, BitConverter.GetBytes(state.Floor));
            PlayerConfigSync.TellAgain(); // the one that the host kept back is forgotten with that word
        }

        private static void SetGold(RunState state)
        {
            if (Player.goldWallet != null) Player.goldWallet.balance = state.Gold;
            if (Player.goldDebtWallet != null) Player.goldDebtWallet.balance = state.Debt;
            GameController.levelGold = state.LevelGold;
            GameController.totalGold = state.TotalGold;
        }

        // relicsOnly: the arcana, and what relics that stay have collected, are left as they are;
        // only what a relic picked at random is taken over.
        // share: not all of it in one picture. False: it was not all, and the same call goes on in the next one.
        private static bool Restore(Player wizard, RunWizard w, bool relicsOnly = false, bool announce = false, WorkShare? share = null)
        {
            _quiet = true;
            try
            {
                // Bought in the hub, and in no save: also given back there.
                if (w.OutfitAltered) OutfitAlteration.Set(wizard, true);
                // Relics look at the arcana when they are put on.
                if (!relicsOnly)
                {
                    if (w.OutfitUpgraded && !OutfitUpgrade.On(wizard)) OutfitUpgrade.Upgrade(wizard);
                    if (w.OutfitLevel.HasValue) OwnOutfit.SetLevel(wizard, w.OutfitLevel.Value);
                    PlayerConfigSync.GiveArcana(wizard, w.Arcana, w.Stock);
                }
                return RestoreRelics(wizard, w, !relicsOnly, announce, share);
            }
            finally
            {
                _quiet = false;
                _putting = false;
            }
        }

        private static bool MayGoOn(WorkShare? share)
        {
            if (share == null) return true;
            if (!share.MayBegin(NowMs)) return false;
#if DEBUG
            MostRelicsInOnePicture = Math.Max(MostRelicsInOnePicture, share.Steps);
            if (TestRelicMs > 0) System.Threading.Thread.Sleep(TestRelicMs);
#endif
            return true;
        }

        private static double NowMs => Time.realtimeSinceStartup * 1000.0;

        private static bool RestoreRelics(Player wizard, RunWizard w, bool memoryToo, bool announce, WorkShare? share)
        {
            HashSet<string> added = _putOn[w.Slot] ?? new HashSet<string>();
            _putOn[w.Slot] = share != null ? added : null;
            Inventory carried = wizard.inventory;
            foreach (Item relic in carried.itemDict.Values.ToList())
                if (!w.Relics.Any(r => r.Group.Length == 0 && r.Id == relic.ID
                                            && (!(memoryToo || RelicMemory.IsPick(r.Id)) || r.Memory == RelicMemory.Of(relic, w.Slot))))
                {
                    if (!MayGoOn(share)) return false;
                    RelicSteps.Begin();
                    carried.RemoveItem(relic.ID, true, LastGuard.IsUsedUp(relic));
                    RelicSteps.End("taking off", relic.ID, w.Slot);
                }

            _putting = true;
            // The groups before their parts; and what takes upgrades away before those that count them.
            foreach (RunRelic relic in w.Relics.OrderBy(r => r.Group.Length > 0).ThenBy(r => !RelicMemory.TakesUpgrades(r.Id)))
            {
                Inventory? into = carried;
                if (relic.Group.Length > 0)
                    into = carried.itemDict.TryGetValue(relic.Group, out Item group) ? PartsOf(group) : null;
                if (into != null && into.ContainsItem(relic.Id)) continue;
                if (into == null || !LootManager.completeItemDict.ContainsKey(relic.Id))
                {
                    Plugin.Log.LogWarning($"[Run] P{w.Slot} cannot carry {ThrottledLog.Printable(relic.Id, 64)}");
                    continue;
                }
                if (!MayGoOn(share)) return false;
                RelicSteps.Begin();
                RelicMemory.BeforePuttingOn(relic.Id, w.Slot, relic.Memory);
                into.AddItem(relic.Id, announce, true);
                RelicSteps.End("putting on", relic.Id, w.Slot);
                // What was upgraded after the relic was found stays so.
                if (memoryToo && RelicMemory.TakesUpgrades(relic.Id)) PlayerConfigSync.GiveArcana(wizard, w.Arcana, w.Stock);
                if (relic.Group.Length == 0) added.Add(relic.Id);
            }
            // Last: a relic that is put on can change what an earlier one counts.
            foreach (RunRelic relic in w.Relics)
                if (relic.Group.Length == 0 && added.Contains(relic.Id) && carried.itemDict.TryGetValue(relic.Id, out Item item)) RelicMemory.AfterPuttingOn(item, relic.Memory);
            _putOn[w.Slot] = null;
            return true;
        }

        private static string Describe(RunState state) => $"{state.Scene}, gold {state.Gold}, debt {state.Debt}; "
            + string.Join("; ", state.Wizards.Select(w => $"P{w.Slot} max {w.MaxHealth}, arcana "
                + string.Join(",", w.Arcana.Concat(new[] { w.Stock }).Select(a => ThrottledLog.Printable(a.ToString(), 66)).ToArray())
                + ", relics " + string.Join(",", w.Relics.Select(r => ThrottledLog.Printable(r.Id, 64) + (r.Memory.Length > 0 ? "=" + ThrottledLog.Printable(r.Memory, 64) : "")).ToArray())).ToArray());

        // -- Relics during the run --------------------------------------------------------------
        //
        // Every screen plays the effects of relics itself, and pickups and purchases are relayed.
        // What a relic breaks, uses up, picks at random or a player drops can differ, so the host
        // sends the list of a wizard's relics whenever it changes, or what one of them picked.

        /// <summary>Guest: the host's last list of this wizard is from before a new build, and the host says no other until it has heard of that one.</summary>
        internal static void ForgetList(int slot)
        {
            _hosts[slot] = null;
            _relics[slot] = null;
        }

        /// <summary>Guest: what a wizard carries follows the host's list here, so a relic that is used up there goes here too.</summary>
        internal static bool HostsListCounts => !Waiting && InRun(ActiveScene.Name);

        private static bool InRun(string scene) =>
            FloorStands(scene) && scene != "PlayerRoom" && scene != "Hub" && !Globals.IsPvPScene;

        // The stream of health does not wait for the list. A wizard with 500 of 500 had 300 on both friends' screens for up to 0.27 s, as its limit there was
        // still the old one (moments-random 2026-12-29_01-55-47, 171.2 s). So any change of relics is told before the next health.
        private static bool _changed;

        private static void InventoryChanged() => _changed = true;

        private static void SendIfChanged()
        {
            if (!_changed) return;
            _changed = false;
            _nextRelicCheck = 0f;
            SendRelics();
        }

        private static void SendRelics()
        {
            float now = Time.unscaledTime;
            if (!NetManager.IsHost || !NetManager.IsConnected || now < _nextRelicCheck) return;
            _nextRelicCheck = now + RelicCheckSec;
            if (!InRun(ActiveScene.Name)) return;
            if (_relicsAgainAt > 0f && now >= _relicsAgainAt)
            {
                _relicsAgainAt = 0f;
                Array.Clear(_relicsSent, 0, _relicsSent.Length);
            }
            for (int slot = 0; slot < NetManager.MaxSlots; slot++) SendRelics(slot);
        }

        private static void SendRelics(int slot)
        {
            Player? wizard = WizardOf(slot);
            if (!SessionLoadout.HasStarted(wizard) || !PlayerConfigSync.IsApplied(slot, wizard!) || RandomBuildSync.Awaits(slot)) return;
            var w = new RunWizard { Slot = (byte)slot };
            AddRelics(w, wizard!);
            string list = ListOf(w);
            if (list == _relicsSent[slot]) return;
            _relicsSent[slot] = list;
            NetManager.SendMsg(MsgType.LootEvent, RunState.SerializeRelics(w));
        }

        /// <summary>
        /// Host, before news of what this relic just did. The list goes out four times a second, so a relic that works as soon as it is there was not on it
        /// yet, and a guest had nothing to show the news with (RootShield's pillars, moments-random 2026-12-28_23-04-22, 137.7 s).
        /// </summary>
        internal static void TellIfNew(int slot, string relic)
        {
            if (NetManager.IsHost && NetManager.IsConnected && !RelicList.Names(_relicsSent[slot], relic) && InRun(ActiveScene.Name)) SendRelics(slot);
        }

        /// <summary>Guest: there is news of this relic. If the wizard does not carry it, the list that came just before is put on now and not later in the frame.</summary>
        internal static void PutOnIfTold(Player wizard, string relic)
        {
            if (!NetManager.IsHost && _relics[wizard.playerID] != null && RelicStrikes.RelicOf(wizard, relic) == null) ApplyRelics(wizard.playerID);
        }

        private static string ListOf(RunWizard w) =>
            string.Join(",", w.Relics.Select(r => r.Group + "/" + r.Id + (RelicMemory.IsPick(r.Id) ? "=" + r.Memory : "")).OrderBy(r => r, StringComparer.Ordinal).ToArray());

        // Guest, from PickupSyncPatch. The latest list counts.
        internal static void ReceiveRelics(byte[] data)
        {
            RunWizard w = RunState.DeserializeRelics(data, NetManager.MaxSlots);
            _relics[w.Slot] = w;
        }

        // only: the list of this wizard, and all of it now.
        private static void ApplyRelics(int? only = null)
        {
            if (NetManager.IsHost || !NetManager.IsConnected || Waiting || !InRun(ActiveScene.Name)) return;
            if (only == null) _share.NewPicture(NowMs);
            for (int slot = 0; slot < _relics.Length; slot++)
            {
                RunWizard? w = _relics[slot];
                Player? wizard = WizardOf(slot);
                if (w == null || only.HasValue && only != slot || !SessionLoadout.HasStarted(wizard)) continue;
                _relics[slot] = null;
                _hosts[slot] = w;
                var has = new RunWizard { Slot = w.Slot };
                AddRelics(has, wizard!);
                bool begun = _putOn[slot] != null;
                if (!begun && ListOf(has) == ListOf(w)) continue;
                if (!begun) Plugin.Log.LogInfo($"[Run] Relics of P{slot}: {ListOf(has)} becomes {ThrottledLog.Printable(ListOf(w), 400)}");
                if (!Restore(wizard!, w, relicsOnly: true, announce: _replaced[slot], share: only == null ? _share : null))
                {
                    _relics[slot] = w; // the rest in the next picture, or a newer list by then
                    return;
                }
                _replaced[slot] = false;
            }
        }

        // Guest: a relic that went or came on this screen alone (a guard used up by a blow that the host's wizard never took) stayed so until the host's own list changed or the next
        // floor began. So the last list goes on counting. One that has just changed here may be what the host has yet to hear of: a token given to a merchant.
        private static void KeepToTheList()
        {
            float now = Time.unscaledTime;
            if (NetManager.IsHost || !NetManager.IsConnected || now < _nextOwnLook) return;
            _nextOwnLook = now + OwnLookSec;
            bool inRun = InRun(ActiveScene.Name);
            if (!inRun) Array.Clear(_hosts, 0, _hosts.Length); // the next run begins with other relics
            _ownLists.BeginRound();
            for (int slot = 0; inRun && slot < _hosts.Length; slot++)
            {
                RunWizard? host = _hosts[slot];
                Player? wizard = WizardOf(slot);
                if (host == null || !SessionLoadout.HasStarted(wizard)) continue;
                var has = new RunWizard { Slot = host.Slot };
                AddRelics(has, wizard!);
                string key = slot.ToString(), here = ListOf(has);
                _ownLists.See(key, here, LoadingScreen.loading || Waiting, now);
                if (here == ListOf(host) || _relics[slot] != null || !_ownLists.Takes(key, here, now)) continue;
                Plugin.Log.LogInfo($"[Run] Relics of P{slot} went apart from the host's by themselves: {here} becomes {ThrottledLog.Printable(ListOf(host), 400)}");
                Restore(wizard!, host, relicsOnly: true);
                foreach (RunRelic back in host.Relics)
                    if (!has.Relics.Any(r => r.Id == back.Id && r.Group == back.Group)) RelicCounts.GivenBack(wizard!, back.Id);
                var after = new RunWizard { Slot = host.Slot };
                AddRelics(after, wizard!);
                if (ListOf(after) != ListOf(host)) _hosts[slot] = null; // it cannot carry one of them: once is enough
            }
            _ownLists.EndRound();
        }

        // Dialogues run on the screen of the player who talks, and these two take a relic without
        // telling the host. The banker and the doctor report their trade as a whole.
        private static bool IsMerchantToken(string id) => id == "TokenShuffler" || id == "TokenTailor";

        private static void RemovePostfix(Inventory __instance, string __0, bool __result)
        {
            if (!__result || _quiet || FloorLootSync.MenuDrops || !IsMerchantToken(__0) || !NetManager.IsConnected || NetManager.IsHost) return;
            Player? own = SessionLoadout.OwnWizard();
            if (own != null && own.inventory == __instance)
                NetManager.SendMsg(MsgType.RelicSpent, System.Text.Encoding.UTF8.GetBytes(__0));
        }

        private static void OnRelicSpent(int sender, byte[] data)
        {
            string id = System.Text.Encoding.UTF8.GetString(data);
            Player? wizard = WizardOf(sender);
            if (wizard == null || !IsMerchantToken(id) || !wizard.inventory.RemoveItem(id, false, false)) return;
            if (id == "TokenTailor" && FloorLootSync.NpcNear<TailorNpc>(wizard) != null) GuestClaims.TailorPaid(sender);
        }

        // -- Both -------------------------------------------------------------------------------

        private sealed class Wallets
        {
            public GoldWallet? Gold, Debt;
            public PlatWallet? Platinum;
        }

        // Player.Start opens new, empty wallets for everybody. In the middle of a run that would
        // take the party's gold as soon as somebody joins.
        private static void StartPrefix(Player __instance, out Wallets? __state)
        {
            __state = null;
            if (!NetManager.SessionActive || GameController.playerScripts == null) return;
            if (GameController.playerScripts.Any(p => p != __instance && SessionLoadout.HasStarted(p)))
                __state = new Wallets { Gold = Player.goldWallet, Debt = Player.goldDebtWallet, Platinum = Player.platWallet };
        }

        private static void StartFinalizer(Wallets? __state)
        {
            if (__state == null) return;
            Player.goldWallet = __state.Gold;
            Player.goldDebtWallet = __state.Debt;
            Player.platWallet = __state.Platinum;
        }
    }
}
