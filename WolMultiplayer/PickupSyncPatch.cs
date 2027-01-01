using System.IO;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // ── Loot & economy RESULT relay (LootEvent 0x18, protocol v3) ────────────
    //
    // Generalizes the SkillPickup relay pattern (record the RESULT, never the
    // inputs — LootManager rolls denominations/prices internally per instance,
    // so replaying inputs would desync) across the PickupItem family and the
    // owner-executed economy flows:
    //
    //   WORLD PICKUPS (only the host's objects count; what guests see on the
    //   floor is a picture of them, see FloorLootSync):
    //     Gold / Platinum / HealthPowerup / ItemDrop collect sites are
    //     postfix-observed on the host; the resulting mutation is relayed and
    //     the guests replay the SAME game-level operation on their state.
    //     Single real object ⇒ single observation ⇒ nobody gets it twice.
    //
    //   OWNER-FLOW RESULTS (store purchases, banker trade, doctor
    //   prescription): executed on the OWNING instance only (NpcOwnershipPatch)
    //     and relayed as observed WALLET DELTAS + grant descriptors — immune
    //     to sale-price/random-roll divergence between instances.
    //
    // Wire format (after [byte kind][byte slot], little-endian):
    //     KindGold       [int32 value][int32 paid]      (what went into the purse, and what paid off the debt)
    //     KindHeal       [int32 healAmount][bool doubled]  (by the host's roll, HealRoll)
    //     KindItem       [string itemID]
    //     KindPlat       [int32 value]
    //     KindStoreBuy   [int32 goldOut][int32 platOut][byte grant][string id][bool free][string words]  (free: a relic paid, FreePurchase; words: what the shopkeeper says, ShopSounds)
    //                    grant: 0=None 1=Item 2=Skill(config-synced) 3=HealAll, then [byte slots with a doubled heal][bool a new potion came, PotionBack]
    //     KindBanker     [int32 platGained][int32 goldGiven][int32 number]  (Network/BankerTrade.cs; to the trader itself: how the trade counts)
    //     KindLoss       [bool arcana][string id]       (a relic took it, RelicChance)
    //     KindRoll       [string relic][string arcana][float roll]  (RelicChance)
    //     KindStrike     [string relic][string skill][int32 seed][float x][float y][int32 target]  (RelicStrikes)
    //     KindShopAnswer [ShopAnswer u8]                (what a shop said to the slot's wizard. Gold: the host; platinum: the buyer. ShopSounds)
    //     KindMeterHeal  []                             (the slot's wizard healed itself with a full meter in a stun: sound and light, MeterHeal)
    //     KindZone       []                             (the slot's wizard came into the arena's signature zone: chime and glow, SignatureZone)
    //     KindDoctor     []                             (the doctor thinks about the slot's wizard, NpcOwnershipPatch)
    //
    // NOT attribute-patched: every patched type sits on game-data static
    // initializers (PROGRESS.md rule 3) — Plugin.ListDeferredPatches applies
    // them, at the title screen or at the latest when somebody connects.
    [ModFeature] // for OnSessionEnd
    internal static class PickupSyncPatch
    {
        internal const byte KindGold = 1;
        internal const byte KindHeal = 2;
        internal const byte KindItem = 3;
        internal const byte KindPlat = 4;
        internal const byte KindStoreBuy = 5;
        internal const byte KindBanker = 6;
        // Host→client summary of its FINAL world-pickup send count; the peer
        // asserts applied == reported at scenario assert time (race-safety:
        // no extra or missing grants). Not counted in the stats itself.
        internal const byte KindParity = 7;

        // Scenario scaffolding (DEBUG-only consumers): a deterministic "client
        // captured its baselines" ack + "client done" signal riding the same
        // reliable channel. Not counted in stats; gameplay code ignores them.
        // Compiled out of Release — never referenced outside AutoTest code.
#if DEBUG
        internal const byte KindScenarioAck = 8;
        internal static bool ScenarioAckReceived;
        internal const byte KindScenarioDone = 9;
        internal static bool ScenarioDoneReceived;
        internal const byte KindScenarioFloor = 11; // host to guest: what lies on the host's floor
        internal static string? ScenarioFloor;
#endif

        // Kinds 10 and 12 are RunState, see RunStateWire.cs and RunRestore.

        internal const byte KindLoss = 13;
        internal const byte KindRoll = 14;
        internal const byte KindStrike = 15; // host to guest
        internal const byte KindBalance = 16; // host to guest, see GoldBalance. Not counted.

        internal const byte KindDoctor = 17;
        internal const byte KindShopAnswer = 18;
        internal const byte KindMeterHeal = 19; // host to guest
        internal const byte KindZone = 20; // host to guest

        internal const byte GrantNone = 0;
        internal const byte GrantItem = 1;
        internal const byte GrantSkill = 2;
        internal const byte GrantHealAll = 3;

        // HealthPowerup.healAmount is private and constant today (25); read it
        // so a game patch that scales it keeps syncing truthfully.
        internal const int FallbackHealAmount = 25;

        // ── Observability + scenario parity counters (per-kind sent/applied) ──
        private static readonly int[] _sentByKind = new int[KindZone + 1];
        private static readonly int[] _appliedByKind = new int[KindZone + 1];
        internal static int StatSentTotal
        {
            get { int t = 0; for (int i = 0; i < _sentByKind.Length; i++) t += _sentByKind[i]; return t; }
        }
        internal static int StatAppliedTotal
        {
            get { int t = 0; for (int i = 0; i < _appliedByKind.Length; i++) t += _appliedByKind[i]; return t; }
        }
        // Heal amount of the most recent heal leg (send OR apply side) so both
        // instances can assert the same expected HP delta.
        internal static int LastRelayedHealAmount;
        // Value carried by the most recent KindParity report (-1 = none yet).
        internal static int LastParitySentTotal = -1;

        // Events whose player has no wizard here yet, or that arrived during a level load, wait
        // in order; everything after them waits too, or a purchase could overtake the gold for it.
        // The limit counts only time outside of level loads.
        private const float HoldLimitSec = 5f;
        private const int MaxHeld = 256;
        private sealed class HeldEvent
        {
            public byte[] Payload = null!;
            public float WaitedSec;
        }
        private static readonly System.Collections.Generic.List<HeldEvent> _held =
            new System.Collections.Generic.List<HeldEvent>();

        private static void OnSessionEnd() => Reset();

        internal static void Reset()
        {
            for (int i = 0; i < _sentByKind.Length; i++) { _sentByKind[i] = 0; _appliedByKind[i] = 0; }
            _held.Clear();
            LastRelayedHealAmount = 0;
            LastParitySentTotal = -1;
#if DEBUG
            ScenarioAckReceived = false;
            ScenarioDoneReceived = false;
            ScenarioFloor = null;
#endif
        }

        // ── Send side ────────────────────────────────────────────────────────
        internal static void SendEvent(byte kind, byte slot, System.Action<BinaryWriter> payload)
        {
            if (!NetManager.IsConnected || slot >= NetManager.MaxSlots) return;
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write(kind);
                w.Write(slot);
                if (payload != null) payload(w);
                w.Flush();
                NetManager.SendMsg(MsgType.LootEvent, ms.ToArray());
            }
            if (kind == KindBalance) return;
            _sentByKind[kind]++;
            if (kind == KindHeal) LogSent("heal", slot);
            else if (kind == KindGold) LogSent("gold", slot);
            else if (kind == KindItem) LogSent("item", slot);
            else if (kind == KindPlat) LogSent("plat", slot);
            else LogSent("kind" + kind, slot);
        }

        private static void LogSent(string what, byte slot) =>
            Plugin.Log.LogInfo($"[Loot] Relayed {what} grant for P{slot} (total sent={StatSentTotal})");

#if DEBUG
        // Scenario-only ack (KindScenarioAck): raw send, stats untouched.
        internal static void SendScenarioAck()
        {
            if (!NetManager.IsConnected) return;
            SendRawLootEvent(KindScenarioAck);
            Plugin.Log.LogInfo("[Loot] Scenario ack sent");
        }

        // Scenario-only completion signal (KindScenarioDone): raw send.
        internal static void SendScenarioDone()
        {
            if (!NetManager.IsConnected) return;
            SendRawLootEvent(KindScenarioDone);
            Plugin.Log.LogInfo("[Loot] Scenario done sent");
        }

        internal static void SendScenarioFloor(string floor) => SendRawLootEvent(KindScenarioFloor, floor);

        private static void SendRawLootEvent(byte kind, string? text = null)
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write(kind);
                w.Write((byte)0);
                if (text != null) w.Write(text);
                w.Flush();
                NetManager.SendMsg(MsgType.LootEvent, ms.ToArray());
            }
        }
#endif

        // ── Observe-and-relay postfix helpers (world pickups) ────────────────

        // Extracts the collecting player from an item trigger collider.
        internal static Player? CollectorFromCollider(Collider2D col)
        {
            if (col == null || col.transform.parent == null) return null;
            var p = col.transform.parent.GetComponent<Player>();
            if (p == null && col.transform.parent.parent != null)
                p = col.transform.parent.parent.GetComponent<Player>();
            return p;
        }

        private const System.Reflection.BindingFlags OwnFields = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public
            | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly;

        /// <summary>The wizard, or the one whose clone or helper this is.</summary>
        internal static Player? OwnerOf(Collider2D col)
        {
            Player? wizard = CollectorFromCollider(col);
            for (Transform? at = col != null && wizard == null ? col.transform : null; at != null; at = at.parent)
                foreach (var part in at.GetComponents<MonoBehaviour>())
                {
                    if (part is Player own) return own;
                    // The clones, decoys and turrets of the game each have a field of this name.
                    for (var type = part != null ? part.GetType() : null; type != null && type != typeof(MonoBehaviour); type = type.BaseType)
                        if (type.GetField("parentPlayer", OwnFields)?.GetValue(part) is Player parent && parent != null) return parent;
                }
            return wizard;
        }

        // The game has counted it: somebody gets the credit, and the guests hear of it in any case.
        private static int TakerOf(FloorDropKind kind, PickupItem item, Collider2D touched)
        {
            Player? owner = OwnerOf(touched);
            if (owner != null) return owner.playerID;
            var distances = new float[NetManager.MaxSlots];
            for (int slot = 0; slot < distances.Length; slot++)
                distances[slot] = PlayerForSlot((byte)slot) is Player wizard ? Vector2.Distance(wizard.transform.position, item.transform.position) : -1f;
            int taker = LootTaker.SlotOf(kind, LootTaker.Nobody, distances);
            ThrottledWarn($"[Loot] {kind} was taken by '{(touched != null ? touched.name : "nothing")}', whose wizard is not known; it is told as P{taker}'s");
            return taker;
        }

        private static void RelayGoldCollected(Gold gold, Collider2D touched)
        {
            int slot = TakerOf(FloorDropKind.Gold, gold, touched);
            FloorLootSync.Taken(gold, slot);
            CoverageHit("F7.pickup.gold-relay");
            // The game has already taken the debt off the coin.
            SendGold((byte)slot, gold.value, _debtBefore - Player.goldDebtWallet.balance);
        }

        internal static void SendGold(byte slot, int value, int paid = 0) =>
            SendEvent(KindGold, slot, w => { w.Write(value); w.Write(paid); });

        private static void RelayPlatCollected(Platinum plat, Collider2D touched)
        {
            int slot = TakerOf(FloorDropKind.Platinum, plat, touched);
            FloorLootSync.Taken(plat, slot);
            CoverageHit("F7.pickup.plat-relay");
            SendEvent(KindPlat, (byte)slot, w => w.Write(1));
        }

        // The game gives these only to the wizard itself, so there is one.
        private static bool HasTaker(PickupItem item, Player? collector)
        {
            if (collector != null) return true;
            ThrottledWarn($"[Loot] {item.GetType().Name} is gone and no wizard was found that took it; the guests hear nothing");
            return false;
        }

        internal static void RelayHealthUsed(HealthPowerup orb, Player? collector)
        {
            if (!HasTaker(orb, collector)) return;
            FloorLootSync.Taken(orb, collector!);
            int amount = FallbackHealAmount;
            var f = AccessUtilHealField();
            if (f != null) amount = Mathf.Max(1, (int)f.GetValue(orb));
            LastRelayedHealAmount = amount;
            CoverageHit("F7.pickup.heal-relay");
            RelayHeal(collector!, amount);
        }

        // Right after the host's own heal.
        internal static void RelayHeal(Player wizard, int amount)
        {
            bool doubled = HealRoll.LastWasDoubled(wizard.health);
            SendEvent(KindHeal, (byte)wizard.playerID, w => { w.Write(amount); w.Write(doubled); });
        }

        internal static void RelayItemAcquired(ItemDrop drop, Player? collector)
        {
            if (!HasTaker(drop, collector) || string.IsNullOrEmpty(drop.itemID)) return;
            FloorLootSync.Taken(drop, collector!);
            CoverageHit("F7.pickup.item-relay");
            string id = drop.itemID;
            SendEvent(KindItem, (byte)collector!.playerID, w => w.Write(id));
        }

        private static System.Reflection.FieldInfo? _healField;
        private static System.Reflection.FieldInfo AccessUtilHealField()
        {
            if (_healField == null)
                _healField = HarmonyLib.AccessTools.Field(typeof(HealthPowerup), "healAmount");
            return _healField;
        }

        // Called by the pump for each received LootEvent. senderSlot 0 = the host.
        // PRIME law: hostile/corrupt frames (including known kinds with truncated payloads)
        // must degrade to a throttled warn + drop, never an exception.
        internal static void Receive(int senderSlot, byte[] data)
        {
            if (data == null || data.Length < 2) return;
            try
            {
                if (data[0] == RunState.RelicsLootKind && !NetManager.IsHost)
                {
                    RunRestore.ReceiveRelics(data);
                    return;
                }
                if (data[0] == RunState.LootKind && !NetManager.IsHost)
                {
                    RunRestore.Receive(data);
                    DropWhatRunStateIncludes();
                    return;
                }
                if (NetManager.IsHost && senderSlot > 0)
                {
                    if (data[0] == KindBanker ? !NpcOwnershipPatch.SettleBankerTrade(senderSlot, ref data) : !GuestMayClaim(data))
                    {
                        ThrottledWarn($"[Loot] Claim of slot {senderSlot} refused (kind {data[0]}, {data.Length} bytes)");
                        return;
                    }
                    if (data[0] == KindItem || data[0] == KindBanker || data[0] == KindRoll || data[0] == KindDoctor || data[0] == KindShopAnswer)
                        NetManager.SendToAllExcept(NetManager.ConnIdOfSlot(senderSlot), MsgType.LootEvent, data);
                }
                ApplyLootEvent(data);
            }
            catch (System.Exception e)
            {
                ThrottledWarn($"[Loot] Malformed LootEvent dropped ({e.GetType().Name}: {e.Message})");
                CoverageHit("F4.apply.malformed-lootevent-dropped");
            }
        }

        // Host. MsgPolicy lets only these kinds through and has set the slot to the sender's own.
        private static bool GuestMayClaim(byte[] data)
        {
            using (var r = new BinaryReader(new MemoryStream(data, 2, data.Length - 2)))
            {
                if (data[0] == KindItem) return GuestClaims.MayHaveRelic(data[1], WireRead.Text(r));
                if (data[0] == KindRoll) return RelicChance.GuestRolls(WireRead.Text(r));
                if (data[0] == KindDoctor) return PlayerForSlot(data[1]) is Player talker && FloorLootSync.NpcNear<DoctorNpc>(talker) != null;
                if (data[0] == KindShopAnswer) return PlayerForSlot(data[1]) is Player buyer && ShopSounds.ShelfNear(buyer) != null;
                return true; // test signals, DEBUG only
            }
        }

        private static void ApplyLootEvent(byte[] data)
        {
            using (var ms = new MemoryStream(data))
            using (var r = new BinaryReader(ms))
            {
                byte kind = r.ReadByte();
                byte slot = r.ReadByte();
                // PRIME law: hostile packets NEVER crash. `kind` is wire-
                // controlled and indexes fixed stats arrays — validate BEFORE
                // any indexed access or retry-hold, else ignore + throttled warn.
                if (!IsKnownKind(kind))
                {
                    ThrottledWarn($"[Loot] Unknown LootEvent kind {kind} dropped (hostile/corrupt frame?)");
                    CoverageHit("F7.apply.unknown-kind-dropped");
                    return;
                }
                bool late = _held.Count > 0 || RunRestore.Waiting || MustWait(kind, slot);
                if (late && (kind == KindStrike || kind == KindDoctor || kind == KindShopAnswer || kind == KindMeterHeal || kind == KindZone)) return; // only worth seeing at its moment
                if (late) Hold(slot, data);
                else ApplyNow(data);
            }
        }

        private static void ApplyNow(byte[] data)
        {
            using (var r = new BinaryReader(new MemoryStream(data)))
            {
                byte kind = r.ReadByte();
                byte slot = r.ReadByte();
                ApplyEvent(kind, slot, PlayerForSlot(slot), r);
#if DEBUG
                if ((kind < KindParity || (kind >= KindLoss && kind != KindBalance)) && !IsAnswer(kind, slot))
                    _appliedByKind[kind]++;
#else
                if (kind != KindParity && kind != KindBalance && !IsAnswer(kind, slot)) _appliedByKind[kind]++;
#endif
            }
        }

        // Every kind this build can legally apply. Explicit switch (not a
        // range check) so out-of-order future kinds can't silently widen it.
        private static bool IsKnownKind(byte k)
        {
            switch (k)
            {
                case KindGold:
                case KindHeal:
                case KindItem:
                case KindPlat:
                case KindStoreBuy:
                case KindBanker:
                case KindParity:
                case KindLoss:
                case KindRoll:
                case KindStrike:
                case KindBalance:
                case KindDoctor:
                case KindShopAnswer:
                case KindMeterHeal:
                case KindZone:
#if DEBUG
                case KindScenarioAck:
                case KindScenarioDone:
                case KindScenarioFloor:
#endif
                    return true;
                default:
                    return false;
            }
        }

        // How the guest's own last trade counts. Every guest gets one as it joins, and no sender counts it.
        private static bool IsAnswer(byte kind, byte slot) => kind == KindBanker && !NetManager.IsHost && slot == NetManager.OwnSlot;

        private static bool RequiresPlayer(byte kind) =>
            kind == KindHeal || kind == KindItem || kind == KindStoreBuy || kind == KindLoss;

        private static bool MustWait(byte kind, int slot) =>
            RequiresPlayer(kind) && (LoadingScreen.loading || PlayerForSlot(slot) == null);

        private static Player? PlayerForSlot(int slot)
        {
            var players = GameController.playerScripts;
            if (players == null || slot < 0 || slot >= players.Length) return null;
            return players[slot];
        }

        // Per-event apply — mirrors the exact vanilla mutation of each kind.
        private static void ApplyEvent(byte kind, byte slot, Player? player, BinaryReader r)
        {
            switch (kind)
            {
                case KindGold: ApplyGold(Sane(r.ReadInt32()), Sane(r.ReadInt32())); break;
                case KindPlat: ApplyPlat(Sane(r.ReadInt32())); break;
                case KindHeal: ApplyHeal(player, r.ReadInt32(), r.ReadBoolean()); break;
                case KindItem: ApplyItem(player, WireRead.Text(r)); break;
                case KindStoreBuy: NpcOwnershipPatch.ApplyStoreBuy(slot, player, r); break;
                case KindBanker:
                    if (!NetManager.IsHost && slot == NetManager.OwnSlot) NpcOwnershipPatch.OwnTradeCounts(r);
                    else NpcOwnershipPatch.ApplyBankerTrade(r);
                    break;
                case KindParity: LastParitySentTotal = r.ReadInt32(); break;
                case KindLoss: RelicChance.ApplyLoss(player, r.ReadBoolean(), WireRead.Text(r)); break;
                case KindRoll: RelicChance.ApplyRoll(player, WireRead.Text(r), WireRead.Text(r), r.ReadSingle()); break;
                case KindStrike: RelicStrikes.Show(player, r); break;
                case KindDoctor: NpcOwnershipPatch.ShowDoctorThinking(player); break;
                case KindShopAnswer: ShopSounds.Answer((ShopAnswer)r.ReadByte(), player); break;
                case KindMeterHeal: MeterHeal.Show(player); break;
                case KindZone: SignatureZone.HostSays(player); break;
                case KindBalance: GoldBalance.Apply(Sane(r.ReadInt32()), Sane(r.ReadInt32()), r.ReadBoolean()); break;
#if DEBUG
                case KindScenarioAck: ScenarioAckReceived = true; break;
                case KindScenarioDone: ScenarioDoneReceived = true; break;
                case KindScenarioFloor: ScenarioFloor = WireRead.Text(r); break;
#endif
                default:
                    Plugin.Log.LogWarning($"[Loot] Unknown LootEvent kind {kind} ignored");
                    break;
            }
        }

        // No real amount of gold or platinum comes near this.
        private const int MaxAmount = 100000;
        internal static int Sane(int amount) => Mathf.Clamp(amount, -MaxAmount, MaxAmount);

        // Vanilla Gold.OnTriggerStay2D mutation block with the host's result (incl. the debt wallet),
        // minus object/animation/sound channels.
        private static void ApplyGold(int value, int paid)
        {
            var owed = Player.goldDebtWallet;
            if (owed != null && paid > 0) owed.Withdraw(Mathf.Min(paid, owed.balance));
            GameController.levelGold += value;
            GameController.totalGold += value;
            if (value > 0) Player.goldWallet.Deposit(value);
            CoverageHit("F7.pickup.gold-apply");
            Plugin.Log.LogInfo($"[Loot] Applied gold +{value}, debt -{paid} (balance={Player.goldWallet.balance}, total sent={StatSentTotal}, applied={StatAppliedTotal})");
        }

        private static void ApplyPlat(int value)
        {
            GameController.levelPlat += value;
            GameController.totalPlat += value;
            BuyerPlatinum.Receive(value);
            CoverageHit("F7.pickup.plat-apply");
            Plugin.Log.LogInfo($"[Loot] Applied plat +{value}");
        }

        private static void ApplyHeal(Player? player, int amount, bool doubled)
        {
            if (player == null || player.health == null) return;
            LastRelayedHealAmount = amount;
            HealRoll.Repeat(player.health, amount, doubled);
            CoverageHit("F7.pickup.heal-apply");
            Plugin.Log.LogInfo($"[Loot] Applied heal +{amount}{(doubled ? " doubled" : "")} to P{player.playerID} (hp={player.health.CurrentHealthValue})");
        }

        private static void ApplyItem(Player? player, string itemID)
        {
            if (player == null || player.inventory == null)
            {
                ThrottledWarn($"[Loot] Item {itemID} arrived with no receiver inventory — dropped");
                return;
            }
            bool added = player.inventory.AddItem(itemID, showNotice: true);
            NpcOwnershipPatch.CloseCursedShelves(itemID);
            CoverageHit("F7.pickup.item-apply");
            if (added) Plugin.Log.LogInfo($"[Loot] Applied item {itemID} to P{player.playerID}");
            else ThrottledWarn($"[Loot] Item {itemID} REJECTED for P{player.playerID} (inventory state diverged?)");
        }

        // ── Waiting events ───────────────────────────────────────────────────
        private static void Hold(byte slot, byte[] payload)
        {
            if (_held.Count == 0)
            {
                CoverageHit("F7.apply.missing-slot-throttled");
                Plugin.Log.LogInfo($"[Loot] Event for P{slot} waits (wizard here: {PlayerForSlot(slot) != null}, loading: {LoadingScreen.loading})");
            }
            else if (_held.Count >= MaxHeld)
            {
                ThrottledWarn("[Loot] Too many waiting events - oldest dropped");
                _held.RemoveAt(0);
            }
            _held.Add(new HeldEvent { Payload = payload });
        }

        // The player left; nobody is there to receive these.
        internal static void DropHeld(int slot) => _held.RemoveAll(e => e.Payload[1] == slot && RequiresPlayer(e.Payload[0]));

        // RunState counts everything that was sent before it. The rest goes to the own save or
        // changes nothing in the run, and has not to wait for a wizard.
        private static void DropWhatRunStateIncludes()
        {
            var waited = _held.ToArray();
            _held.Clear();
            foreach (var e in waited)
            {
                byte kind = e.Payload[0];
                if (kind != KindGold && kind != KindHeal && kind != KindItem && kind != KindStoreBuy && kind != KindLoss) ApplyNow(e.Payload);
            }
        }

        // Every frame, both roles.
        internal static void PumpRetries()
        {
            if (RunRestore.Waiting) return;
            if (!LoadingScreen.loading)
                foreach (var e in _held) e.WaitedSec += Time.unscaledDeltaTime;

            while (_held.Count > 0)
            {
                var next = _held[0];
                byte kind = next.Payload[0], slot = next.Payload[1];
                bool mustWait = MustWait(kind, slot);
                LootHold.Step step = LootHold.Next(mustWait, next.WaitedSec, HoldLimitSec, kind == KindStoreBuy);
                if (step == LootHold.Step.Wait) return;
                if (mustWait) Plugin.Log.LogError($"[Loot] Event kind {kind} for P{slot} waited {HoldLimitSec}s without a wizard");
                _held.RemoveAt(0);
                if (step == LootHold.Step.Drop) continue;
                try { ApplyNow(next.Payload); }
                catch (System.Exception e) { ThrottledWarn($"[Loot] Malformed LootEvent dropped ({e.GetType().Name}: {e.Message})"); }
            }
        }

        private static float _lastWarnTime = -10f;
        private static void ThrottledWarn(string message)
        {
            if (Time.unscaledTime - _lastWarnTime < 2f) return;
            _lastWarnTime = Time.unscaledTime;
            Plugin.Log.LogWarning(message);
        }

        internal static void CoverageHit(string tag)
        {
#if DEBUG
            WolMultiplayer.AutoTest.CoverageProbe.Hit(tag);
#endif
        }

        // ── Harmony bridges (registered deferred from Plugin) ────────────────
        // Observe-and-relay: capture the pre-call state in the prefix, relay in
        // the postfix only when THIS call flipped it (single physical collect).
        // __0 positional binding keeps one bridge per signature family valid
        // across subclasses whose parameter names differ.
        // A guest's loot on the floor is only a picture of the host's, see FloorLootSync.
        private static bool HostRelays => NetManager.IsConnected && NetManager.IsHost;
        private static bool _wasCollected;
        private static bool _wasActive;

        private static readonly System.Reflection.FieldInfo GoldCollectedField =
            HarmonyLib.AccessTools.Field(typeof(Gold), "isCollected");
        private static readonly System.Reflection.FieldInfo PlatCollectedField =
            HarmonyLib.AccessTools.Field(typeof(Platinum), "isCollected");

        private static int _debtBefore;

        internal static void GoldPrefix(Gold __instance)
        {
            _debtBefore = Player.goldDebtWallet.balance;
            _wasCollected = GoldCollectedField != null && (bool)GoldCollectedField.GetValue(__instance);
        }
        internal static void GoldPostfix(Gold __instance, Collider2D __0)
        {
            if (!HostRelays || _wasCollected || GoldCollectedField == null) return;
            if (!(bool)GoldCollectedField.GetValue(__instance)) return;
            RelayGoldCollected(__instance, __0);
        }
        internal static void PlatinumPrefix(Platinum __instance)
        {
            _wasCollected = PlatCollectedField != null && (bool)PlatCollectedField.GetValue(__instance);
        }
        internal static void PlatinumPostfix(Platinum __instance, Collider2D __0)
        {
            if (!HostRelays || _wasCollected || PlatCollectedField == null) return;
            if (!(bool)PlatCollectedField.GetValue(__instance)) return;
            RelayPlatCollected(__instance, __0);
        }
        // HealthPowerup / ItemDrop disable themselves on a successful
        // collection — the RESULT signal is "was active before this call,
        // inactive after". A failed attempt (full HP, inventory full,
        // prompt-only branch) leaves it active and never relays.
        internal static void HealthOrbPrefix(HealthPowerup __instance) { _wasActive = __instance.gameObject.activeSelf; }
        internal static void HealthOrbPostfix(HealthPowerup __instance, Collider2D __0)
        {
            if (!HostRelays || !_wasActive || __instance.gameObject.activeSelf) return;
            RelayHealthUsed(__instance, CollectorFromCollider(__0));
        }
        internal static void ItemDropActivePrefix(ItemDrop __instance) { _wasActive = __instance.gameObject.activeSelf; }
        internal static void ItemDropStayPostfix(ItemDrop __instance, Collider2D __0)
        {
            if (!HostRelays || !_wasActive || __instance.gameObject.activeSelf) return;
            RelayItemAcquired(__instance, CollectorFromCollider(__0));
        }
        internal static void ItemDropInteractPostfix(ItemDrop __instance, Player __0)
        {
            if (!HostRelays || !_wasActive || __instance.gameObject.activeSelf) return;
            RelayItemAcquired(__instance, __0);
        }

        // ── Legacy skill-pickup sync (SkillPickup 0x0C, unchanged semantics) ──

        // Host → relay every skill acquisition.
        internal static void PickUpSkillPostfix(Player __instance, string givenID,
            bool isSignature, bool isEmpowered)
        {
            if (!NetManager.IsConnected || !NetManager.IsHost) return;
            if (__instance == null) return;

            var from = _takingFrame == Time.frameCount ? _taking : null;
            _taking = null;
            NetManager.SendMsg(MsgType.SkillPickup, new SkillTaken
            {
                Slot = (byte)__instance.playerID, Skill = givenID ?? string.Empty, Signature = isSignature, Empowered = isEmpowered,
                FromFloor = from != null, X = from?.x ?? 0f, Y = from?.y ?? 0f,
            }.Write());
            Plugin.Log.LogInfo($"[Pickup] Relayed: P{__instance.playerID} {givenID} sig={isSignature} emp={isEmpowered}");
        }

        // Host: the drop that is being taken. The game gives the arcana in the same call.
        private static Vector2? _taking;
        private static int _takingFrame;

        internal static void SkillDropOnInteractPrefix(SkillDrop __instance)
        {
            // A guest takes none by itself: FloorLootSync.InteractPrefix holds the game's method back there.
            if (!NetManager.IsHost) return;
            _taking = __instance.transform.position;
            _takingFrame = Time.frameCount;
        }

        internal static void ApplySkillPickup(byte[] data)
        {
            if (RunRestore.Postpone(data)) return;
            SkillTaken taken = SkillTaken.Read(data);
            byte playerID = taken.Slot;
            string skillID = taken.Skill;
            var players = GameController.playerScripts;
            if (players == null || playerID >= players.Length || players[playerID] == null)
            {
                Plugin.Log.LogWarning($"[Pickup] Player {playerID} missing — pickup {skillID} dropped");
                return;
            }
            var player = players[playerID];
            player.PickUpSkill(skillID, taken.Signature, taken.Empowered);

            // Remove the matching local ground item, unless the host tells about it itself (FloorLootSync). The host names the place
            // where its own lay: a drop does not move with anybody, while the one who took it can stand units off here.
            SkillDrop? best = null;
            float bestDist = 6f; // one that still flies to its place is not farther from it
            foreach (var sd in Object.FindObjectsOfType<SkillDrop>())
            {
                if (!taken.FromFloor || sd.skillID != skillID || FloorLootSync.IsMirror(sd)) continue;
                float d = Vector2.Distance(sd.transform.position, new Vector2(taken.X, taken.Y));
                if (d < bestDist) { bestDist = d; best = sd; }
            }
            if (best != null) best.Disable();

            Plugin.Log.LogInfo($"[Pickup] Applied: P{playerID} {skillID} " +
                $"(ground item {(best != null ? "removed" : "not found")})");
        }
    }
}
