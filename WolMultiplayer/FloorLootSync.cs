using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Diagnostics;
using WolMultiplayer.Network;
using Object = UnityEngine.Object;

namespace WolMultiplayer
{
    // Loot on the floor: coins, platinum, health orbs, the mana orbs of the hub, relics and arcana. Only the host drops
    // any and decides who gets it. It gives each drop an id and sends once where it lies or lands,
    // and once that it is gone and who took it (MsgType.FloorLoot). Where a coin is in between is
    // each screen's own business: it hops and flies to a wizard by the game's own code.
    //
    // A guest drops nothing itself. It creates the host's drops from the game's own pool, and they
    // only look and sound like loot: what a pickup is worth arrives as a LootEvent or SkillPickup.
    // When the guest's own wizard takes one it reacts at once; if the host does not confirm that,
    // the drop comes back.
    //
    // What a guest's own menu or dialogue drops is asked of the host with the same message type.
    // The arcana of a PvP match keep their own message, see PvpSkillDropRelayPatch; the souls of the
    // fallen come with FallenState.
    [ModFeature]
    internal static class FloorLootSync
    {
        private const float ConfirmSec = 1.5f;  // game time
        private const float FreshSec = 0.5f;    // what waited longer is put down without hop and sound
        private const float NpcRangeSlack = 3f;
        private const int BronzeCoin = 1, SilverCoin = 5;

        private sealed class HostDrop
        {
            public FloorDrop Drop = null!;
            public PickupItem Item = null!;
            public float FixedTime;
            public byte Taker = FloorLootWire.Nobody;
            public bool Sent, Unnamed;
        }

        private sealed class Mirror
        {
            public FloorDrop Drop = null!;
            public PickupItem? Item;        // null until the floor is ready, or when the pool reused it
            public bool Created, Quiet;
            public float Received;          // unscaled time
            public bool Predicted;          // taken by the own wizard on this screen, not confirmed yet
            public float PredictedAt;       // game time
            public float PredictedOnClock;  // for the recording: slow motion and long frames are not in it
            public Vector2 LayAt;           // where it was then
            public bool Refused;            // the host did not confirm a pickup: leave it to the host
            public GameObject? Glow;        // on the wizard that took an orb
        }

        private static readonly FieldInfo GoldCollected = AccessTools.Field(typeof(Gold), "isCollected");
        private static readonly FieldInfo GoldAnim = AccessTools.Field(typeof(Gold), "anim");
        private static readonly FieldInfo PlatCollected = AccessTools.Field(typeof(Platinum), "isCollected");
        private static readonly FieldInfo PlatAnim = AccessTools.Field(typeof(Platinum), "anim");
        private static readonly FieldInfo DoctorOrbs = AccessTools.Field(typeof(DoctorNpc), "healthDropCount");
        private static readonly FieldInfo BankerBonus = AccessTools.Field(typeof(BankerNpc), "bonusAmount");
        private static readonly FieldInfo PrescriptionWritten = AccessTools.Field(typeof(DoctorNpc), "prescriptionWritten");
        private static readonly FieldInfo GoldTraded = AccessTools.Field(typeof(BankerNpc), "goldTraded");
        private static readonly FieldInfo PickupDelay = AccessTools.Field(typeof(PickupItem), "autoPickupDelayTimer");
        private static readonly FieldInfo Wizards = AccessTools.Field(typeof(PickupItem), "players");

        /// <summary>The wizards that stand at it.</summary>
        internal static List<Player> WizardsAt(PickupItem item) => (List<Player>)Wizards.GetValue(item);

        // host
        private static readonly List<HostDrop> _drops = new List<HostDrop>();
        private static readonly List<FloorGone> _gone = new List<FloorGone>();
        private static readonly List<FloorDrop> _fresh = new List<FloorDrop>(); // of this frame
        private static readonly HashSet<string> _served = new HashSet<string>(); // NPC gifts, once per wizard
        private static ushort _lastId;
        private static bool _scanned;

        // guest
        private static readonly List<Mirror> _mirrors = new List<Mirror>();
        private static bool _creating;

        /// <summary>Guest: the equipment menu drops a relic, which is asked of the host as a whole.</summary>
        internal static bool MenuDrops { get; private set; }

        /// <summary>What lies on the floor on this screen now and was reported to the recorder when it appeared.</summary>
        internal static IEnumerable<FloorDrop> LyingNow()
        {
            foreach (var drop in _drops)
                if (drop.Sent) yield return drop.Drop;
            foreach (var mirror in _mirrors)
                if (mirror.Item != null && !mirror.Predicted && !mirror.Refused) yield return mirror.Drop;
        }

#if DEBUG
        internal static int StatShown, StatPredicted, StatRestored, StatOrbsTaken;

        // What became of a coin or platinum on this screen.
        internal sealed class CoinEnd
        {
            public int Id, Taker; // Nobody: no wizard was seen taking it
            public string What = "";
            public Vector2 Lay, At; // where it went to whoever took it
            public bool ToClone;    // that was at a clone of the taker, not at the wizard itself
        }

        internal static readonly List<CoinEnd> CoinEnds = new List<CoinEnd>();

        private static void NoteEnd(FloorDrop drop, PickupItem? item, int taker)
        {
            if (drop.Kind != FloorDropKind.Gold && drop.Kind != FloorDropKind.Platinum) return;
            Vector2 at = item != null ? (Vector2)item.transform.position : default;
            CoinEnds.Add(new CoinEnd
            {
                Id = drop.Id, Taker = taker, Lay = new Vector2(drop.RestX, drop.RestY), At = at, ToClone = Wizard(taker) is Player wizard && wizard != null && CloneDashes.IsAtClone(wizard, at),
                What = item is Gold gold ? "Gold" + gold.value : item is Platinum ? "Platinum" : "nothing"
            });
        }

        // The coins and platinum on this screen that nobody has taken yet, by id.
        internal static Dictionary<int, PickupItem> CoinsNow()
        {
            var coins = new Dictionary<int, PickupItem>();
            void Add(int id, PickupItem? item)
            {
                if ((item is Gold || item is Platinum) && item.gameObject.activeSelf) coins[id] = item;
            }
            foreach (var drop in _drops) Add(drop.Drop.Id, drop.Item);
            foreach (var mirror in _mirrors)
                if (!mirror.Predicted) Add(mirror.Drop.Id, mirror.Item);
            return coins;
        }
#endif

        private static bool IsGuest => NetManager.IsConnected && !NetManager.IsHost;
        private static bool Hosting => NetManager.IsHost && NetManager.HostsSession;

        internal static bool GuestFloorReady =>
            !LoadingScreen.loading && !SpawnSync.ClientGenActive && GameController.itemSpawner != null &&
            NetManager.PendingSceneName == null && GameController.queuedLevelName == string.Empty;

        private static void Init(BepInEx.Configuration.ConfigFile cfg)
        {
            NetManager.Handle(MsgType.FloorLoot, (from, data) =>
            {
                if (NetManager.IsHost) HostRequested(from, FloorLootWire.ReadRequest(data));
                else GuestReceive(FloorLootWire.Read(data));
            });
            WorldReplay.Served += (connId, slot) => SendAllTo(slot);
            Pump.Add(656, "floor loot", () => Tick());
        }

        private static IEnumerable<Action> PatchParts(Harmony h)
        {
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(FloorLootSync), name);
            yield return () =>
            {
                h.Patch(AccessTools.Method(typeof(ItemSpawner), "SpawnItem"),
                    prefix: Own(nameof(SpawnItemPrefix)), postfix: Own(nameof(SpawnItemPostfix)));
                h.Patch(AccessTools.Method(typeof(RelicDrop), "Update"),
                    prefix: Own(nameof(RelicDropPrefix)), postfix: Own(nameof(RelicDropPostfix)));
                // These use what SpawnItem returns, or play a sound for it.
                h.Patch(AccessTools.Method(typeof(ItemSpawner), "SpawnGoldValue"), prefix: Own(nameof(NotOnGuest)));
                h.Patch(AccessTools.Method(typeof(ItemRespawner), "Update"), prefix: Own(nameof(NotOnGuest)));
                h.Patch(AccessTools.Method(typeof(LootManager), "DropSoul"), prefix: Own(nameof(NotOnGuest)));
            };
            yield return () =>
            {
                h.Patch(AccessTools.Method(typeof(LootManager), "DropItem"), prefix: Own(nameof(NotOnGuest)));
                h.Patch(AccessTools.Method(typeof(LootManager), "DropSkill"), prefix: Own(nameof(DropSkillPrefix)));
                h.Patch(AccessTools.Method(typeof(Gold), "OnTriggerStay2D"), prefix: Own(nameof(CoinPrefix)));
                h.Patch(AccessTools.Method(typeof(Platinum), "OnTriggerStay2D"), prefix: Own(nameof(CoinPrefix)));
                h.Patch(AccessTools.Method(typeof(HealthPowerup), "OnTriggerEnter2D"), prefix: Own(nameof(OrbPrefix)));
                h.Patch(AccessTools.Method(typeof(ManaPowerup), "OnTriggerStay2D"), prefix: Own(nameof(ManaPrefix)), postfix: Own(nameof(ManaPostfix)));
            };
            yield return () =>
            {
                h.Patch(AccessTools.Method(typeof(ItemDrop), "OnTriggerStay2D"), prefix: Own(nameof(RelicStayPrefix)));
                h.Patch(AccessTools.Method(typeof(ItemDrop), "OnInteract"), prefix: Own(nameof(InteractPrefix)));
                h.Patch(AccessTools.Method(typeof(SkillDrop), "OnInteract"), prefix: Own(nameof(InteractPrefix)));
                h.Patch(AccessTools.Method(typeof(InventoryMenu), "HandleDropItem"),
                    prefix: Own(nameof(MenuDropPrefix)), finalizer: Own(nameof(MenuDropFinalizer)));
                h.Patch(AccessTools.Method(typeof(DoctorNpc), "WritePrescription"), postfix: Own(nameof(DoctorPostfix)));
            };
            yield return () =>
            {
                h.Patch(AccessTools.Method(typeof(BankerNpc), "TradeGold"), postfix: Own(nameof(BankerPostfix)));
                _scanned = false; // what fell before these patches
            };
        }

        private static void OnSceneLoaded(string scene)
        {
            // A scene loaded on top of the current one leaves the floor as it is.
            if (SceneManager.GetActiveScene().name != scene) return;
            _drops.Clear();
            _gone.Clear();
            _served.Clear();
            if (NetManager.IsHost)
                NetManager.SendMsg(MsgType.FloorLoot, FloorLootWire.Write(new FloorLootMessage { Reset = true }));

            // Loading emptied the pool; whatever is still listed belongs to the new floor.
            foreach (var mirror in _mirrors)
            {
                mirror.Item = null;
                mirror.Created = false;
            }
        }

        private static void OnSessionEnd()
        {
            _drops.Clear();
            _gone.Clear();
            _served.Clear();
            _mirrors.Clear();
            _scanned = false;
        }

        private static void Tick()
        {
            if (Hosting) HostTick();
            else if (IsGuest && GuestFloorReady)
            {
                GuestTick();
                NpcOwnershipPatch.GiveBackTooMuch();
            }
        }

        // ---- the game's drops ----

        private static bool NotOnGuest() => !IsGuest;

        // In a match SpawnItem refuses the arcana, but the sound stays.
        private static bool DropSkillPrefix() => !IsGuest || GameController.pvpOn;

        private static bool SpawnItemPrefix(ref PickupItem __result)
        {
            if (!IsGuest || _creating || PvpSkillDropRelayPatch.Applying) return true;
            __result = null!;
            return false;
        }

        private static void SpawnItemPostfix(Vector2 spawnLocation, PickupItem __result)
        {
            if (Hosting && __result != null) Register(__result, spawnLocation);
        }

        // Puts one relic down outside of the pool, then removes itself.
        private static bool RelicDropPrefix(RelicDrop __instance, ItemDrop ___currentItem)
        {
            if (!IsGuest) return true;
            if (___currentItem != null) Object.Destroy(___currentItem.gameObject);
            Object.Destroy(__instance.gameObject);
            return false;
        }

        private static void RelicDropPostfix(bool ___spawnCompleted, ItemDrop ___currentItem)
        {
            if (!Hosting || !___spawnCompleted || ___currentItem == null) return;
            if (___currentItem.gameObject.activeSelf && Find(___currentItem) == null)
                Register(___currentItem, ___currentItem.transform.position);
        }

        // ---- host ----

        private static HostDrop? Find(PickupItem item) => _drops.Find(d => d.Item == item);

        private static void Register(PickupItem item, Vector2 from)
        {
            if (!KindOf(item, out FloorDropKind kind)) return;
            HostDrop? before = Find(item); // the pool took it from the floor
            if (before != null) Remove(before);

            bool hops = !item.finishedMoving;
            _drops.Add(new HostDrop
            {
                Item = item,
                FixedTime = Time.fixedTime,
                Drop = new FloorDrop
                {
                    Id = NextId(), Kind = kind, Hops = hops, X = from.x, Y = from.y,
                    RestX = item.targetVector.x, RestY = item.targetVector.y
                }
            });
        }

        // False for what is not synced here.
        private static bool KindOf(PickupItem item, out FloorDropKind kind)
        {
            kind = FloorDropKind.Gold;
            if (item is Gold) return true;
            if (item is Platinum) kind = FloorDropKind.Platinum;
            else if (item is HealthPowerup) kind = FloorDropKind.Health;
            else if (item is ManaPowerup) kind = FloorDropKind.Mana;
            else if (item is ItemDrop) kind = FloorDropKind.Relic;
            else if (item is SkillDrop && !GameController.pvpOn) kind = FloorDropKind.Skill;
            else return false;
            return true;
        }

        private static ushort NextId()
        {
            do _lastId++;
            while (_drops.Exists(d => d.Drop.Id == _lastId));
            return _lastId;
        }

        private static void Remove(HostDrop drop)
        {
            _drops.Remove(drop);
            if (!drop.Sent) return;
            _gone.Add(new FloorGone { Id = drop.Drop.Id, Taker = drop.Taker });
#if DEBUG
            NoteEnd(drop.Drop, drop.Item, drop.Taker);
#endif
            SyncRecorder.LootGone(drop.Drop.Id, Wizard(drop.Taker));
        }

#if DEBUG
        /// <summary>For tests: the guests have been told that this one lies here.</summary>
        internal static bool HasTold(PickupItem item) => Find(item) is HostDrop drop && drop.Sent;
#endif

        // From the pickup hooks: this wizard gets it.
        internal static void Taken(PickupItem item, Player taker)
        {
            if (taker != null) Taken(item, taker.playerID);
        }

        internal static void Taken(PickupItem item, int slot)
        {
            if (!Hosting) return;
            HostDrop? drop = Find(item);
            if (drop != null) drop.Taker = (byte)slot;
        }

        private static void HostTick()
        {
            if (!_scanned)
            {
                _scanned = true;
                foreach (var item in Object.FindObjectsOfType<PickupItem>())
                {
                    // Not what belongs to the scene itself, nor a relic that is still to come.
                    if (item is SkillDrop card && card.startActivated || Find(item) != null) continue;
                    if (item is ItemDrop relic && string.IsNullOrEmpty(relic.itemID)) continue;
                    Register(item, item.transform.position);
                }
            }

            for (int i = _drops.Count - 1; i >= 0; i--)
            {
                var drop = _drops[i];
                // The orb out of a chest that a wizard stands on is taken before the guests know of it: they are told of it now, and in the next
                // frame that it is gone. Else they saw and heard nothing (playthrough-air 2026-12-28_10-42-22, 169.5 s).
                if (drop.Item != null && drop.Taker != FloorLootWire.Nobody && !drop.Sent && !drop.Unnamed) continue;
                if (drop.Item == null || !drop.Item.gameObject.activeSelf || drop.Taker != FloorLootWire.Nobody) Remove(drop);
            }

            _fresh.Clear();
            foreach (var one in _drops)
            {
                // One that does not hop may still be moved a little, by the next physics step.
                if (one.Sent || one.Unnamed || !one.Drop.Hops && one.Taker == FloorLootWire.Nobody && Time.fixedTime <= one.FixedTime) continue;
                Describe(one);
                if (FloorLootWire.IsNamed(one.Drop.Kind) && (one.Drop.Name.Length == 0 || one.Drop.Name.Length > FloorLootWire.MaxName))
                {
                    Plugin.Log.LogWarning($"[Floor] A {one.Drop.Kind} without a usable name ('{one.Drop.Name}') is not shown to guests.");
                    one.Unnamed = true;
                    continue;
                }
                one.Sent = true;
                _fresh.Add(one.Drop);
                SyncRecorder.LootShown(one.Drop);
            }
            if (_fresh.Count == 0 && _gone.Count == 0) return;
            foreach (var message in Pack(_gone, _fresh)) NetManager.SendMsg(MsgType.FloorLoot, FloorLootWire.Write(message));
            _gone.Clear();
        }

        // What is only known some time after SpawnItem.
        private static void Describe(HostDrop one)
        {
            var drop = one.Drop;
            drop.HasLifeTime = one.Item.useLifeTime;
            if (!drop.Hops)
            {
                Vector2 at = one.Item.transform.position;
                drop.X = drop.RestX = at.x;
                drop.Y = drop.RestY = at.y;
            }
            if (one.Item is Gold gold) drop.Coin = (byte)(gold.value == BronzeCoin ? 0 : gold.value == SilverCoin ? 1 : 2);
            else if (one.Item is ItemDrop relic) drop.Name = relic.itemID;
            else if (one.Item is SkillDrop card)
                drop.Name = (card.lockedSkillSelected ? "New" : "") + card.skillID +
                            (card.isSignature ? "Signature" : card.isEmpowered ? "Empowered" : "");
        }

        private static List<FloorLootMessage> Pack(List<FloorGone> gone, List<FloorDrop> drops)
        {
            var messages = new List<FloorLootMessage>();
            for (int g = 0, d = 0; g < gone.Count || d < drops.Count || messages.Count == 0;)
            {
                var message = new FloorLootMessage();
                while (g < gone.Count && message.Gone.Count < FloorLootWire.MaxGone) message.Gone.Add(gone[g++]);
                while (d < drops.Count && message.Drops.Count < FloorLootWire.MaxDrops) message.Drops.Add(drops[d++]);
                messages.Add(message);
            }
            return messages;
        }

        // A newcomer finds everything at rest.
        private static void SendAllTo(int slot)
        {
            var lying = new List<FloorDrop>();
            foreach (var one in _drops)
            {
                if (!one.Sent || one.Item == null || !one.Item.gameObject.activeSelf) continue;
                var drop = one.Drop;
                Vector2 at = one.Item.finishedMoving ? (Vector2)one.Item.transform.position : new Vector2(drop.RestX, drop.RestY);
                lying.Add(new FloorDrop
                {
                    Id = drop.Id, Kind = drop.Kind, HasLifeTime = drop.HasLifeTime, Coin = drop.Coin, Name = drop.Name,
                    X = at.x, Y = at.y
                });
            }
            var messages = Pack(new List<FloorGone>(), lying);
            messages[0].Reset = true;
            foreach (var message in messages)
            {
                message.AlreadyLying = true;
                NetManager.SendToSlot(slot, MsgType.FloorLoot, FloorLootWire.Write(message));
            }
            Plugin.Log.LogInfo($"[Floor] {lying.Count} drops sent to slot {slot}.");
        }

        // ---- guest ----

        internal static bool IsMirror(PickupItem item) => MirrorOf(item) != null;

        private static Mirror? MirrorOf(PickupItem item) => _mirrors.Find(m => m.Item == item);

        private static void GuestReceive(FloorLootMessage message)
        {
            if (message.Reset)
            {
                foreach (var mirror in _mirrors) TakeAway(mirror);
                _mirrors.Clear();
            }
            foreach (var gone in message.Gone)
            {
                Mirror? mirror = _mirrors.Find(m => m.Drop.Id == gone.Id);
                if (mirror == null) continue;
                _mirrors.Remove(mirror);
                // Both messages came in one frame (343.7 s of the same run).
                if (!mirror.Created && !mirror.Quiet && gone.Taker != FloorLootWire.Nobody && GuestFloorReady) Create(mirror);
                bool shown = gone.Taker != FloorLootWire.Nobody && (mirror.Predicted || ShowPickup(mirror, gone.Taker));
                bool stays = mirror.Predicted && gone.Taker != NetManager.OwnSlot && !GoesTo(mirror, gone.Taker);
                // To whom it was seen to go on this screen, which is what the recordings compare, and not whom the host named.
                if (mirror.Created) SyncRecorder.LootGone(gone.Id, shown ? Wizard(stays ? NetManager.OwnSlot : gone.Taker) : null);
                if (!shown) TakeAway(mirror);
#if DEBUG
                NoteEnd(mirror.Drop, mirror.Item, shown ? gone.Taker : FloorLootWire.Nobody);
#endif
            }
            foreach (var drop in message.Drops)
            {
                _mirrors.RemoveAll(m => m.Drop.Id == drop.Id);
                _mirrors.Add(new Mirror { Drop = drop, Quiet = message.AlreadyLying, Received = Time.unscaledTime });
            }
        }

        private static void TakeAway(Mirror mirror)
        {
            if (mirror.Item != null && mirror.Item.gameObject.activeSelf) mirror.Item.Disable();
        }

        private static void GuestTick()
        {
            bool interact = InputCapture.AnyPlayerButtonDown("Interact") && MayInteract(Wizard(NetManager.OwnSlot));
            for (int i = 0; i < _mirrors.Count; i++)
            {
                var mirror = _mirrors[i];
                if (mirror.Predicted && Time.time - mirror.PredictedAt > ConfirmSec) Restore(mirror);
                if (!mirror.Created) Create(mirror);
                else if (interact && mirror.Item != null && mirror.Item.requireInteract && mirror.Item.gameObject.activeSelf)
                {
                    // The device itself answers Interact on the host only.
                    var there = WizardsAt(mirror.Item);
                    Player? own = there.Find(p => p != null && p.playerID == NetManager.OwnSlot);
                    if (own != null) Touched(mirror.Item, own.playerID);
                }
            }
        }

        // The condition of PickupItem.HandleInteractRequirement.
        private static bool MayInteract(Player? wizard)
        {
            if (wizard == null || wizard.fsm == null || wizard.fsm.currentState == null) return false;
            string state = wizard.fsm.currentStateName;
            return state.Contains("Idle") || state.Contains("Run") ||
                   wizard.fsm.currentState is Player.SkillState skill && skill.isDash;
        }

        private static void Create(Mirror mirror)
        {
            var drop = mirror.Drop;
            bool quiet = mirror.Quiet || Time.unscaledTime - mirror.Received > FreshSec;
            bool hops = drop.Hops && !quiet;
            var at = hops ? new Vector2(drop.X, drop.Y) : new Vector2(drop.RestX, drop.RestY);

            mirror.Created = true;
            PickupItem? item;
            _creating = true;
            try
            {
                item = GameController.itemSpawner.SpawnItem((ItemSpawner.PoolType)(byte)drop.Kind, at, false, 0f, drop.Name,
                                                            false, drop.HasLifeTime, false, quiet);
            }
            finally { _creating = false; }
            if (item == null)
            {
                Plugin.Log.LogWarning($"[Floor] The game made no {drop.Kind} for drop {drop.Id}.");
                return;
            }

            Mirror? before = MirrorOf(item); // the pool took it from the floor
            if (before != null) before.Item = null;
            mirror.Item = item;
            if (hops)
            {
                item.targetVector = new Vector2(drop.RestX, drop.RestY);
                item.SetInitDistance();
            }
            if (item is Gold gold) gold.SetValue((CoinType)drop.Coin);
            if (!quiet && FloorLootWire.IsNamed(drop.Kind)) PlaySound(drop.Kind == FloorDropKind.Skill ? "DropSpell" : "DropItem");
            if (!mirror.Refused) SyncRecorder.LootShown(drop);
#if DEBUG
            StatShown++;
#endif
        }

        // The own wizard takes it on this screen before the host has said so.
        private static void Touched(PickupItem item, int slot)
        {
            if (slot != NetManager.OwnSlot) return;
            Mirror? mirror = MirrorOf(item);
            if (mirror == null || mirror.Predicted || mirror.Refused) return;
            // A hop ends near its target, not on it. One still in the air is only known to end about there.
            Vector2 layAt = item.finishedMoving ? (Vector2)item.transform.position : new Vector2(mirror.Drop.RestX, mirror.Drop.RestY);
            if (!ShowPickup(mirror, slot)) return;
            mirror.LayAt = layAt;
            mirror.Predicted = true;
            mirror.PredictedAt = Time.time;
            mirror.PredictedOnClock = Time.realtimeSinceStartup;
#if DEBUG
            StatPredicted++;
#endif
        }

        // Two wizards reached it together. The own one had it here, but on the host the other one was first: the coin and its number go there, and the glow of
        // the healing too. Its sound has been heard. Nobody: it was gone before anybody came. False: the coin had been and gone, so it was seen to go to the own wizard.
        private static bool GoesTo(Mirror mirror, int slot)
        {
            if (mirror.Glow != null) Object.Destroy(mirror.Glow);
            Player? wizard = Wizard(slot);
            if (wizard == null) return false;
            if (mirror.Drop.Kind == FloorDropKind.Health) Glow(mirror, wizard);
            else if (mirror.Drop.Kind == FloorDropKind.Mana) Refresh(mirror, wizard);
            else if (mirror.Drop.Kind == FloorDropKind.Gold || mirror.Drop.Kind == FloorDropKind.Platinum)
            {
                if (mirror.Item == null || !mirror.Item.gameObject.activeSelf) return false;
                mirror.Item.transform.position = wizard.transform.position;
            }
            return true;
        }

        private static void Glow(Mirror mirror, Player wizard) =>
            mirror.Glow = (GameObject)Object.Instantiate((Object)HealthPowerup.EffectPrefab, wizard.transform.position, Quaternion.identity, wizard.transform);

        // The full meter comes with the wizard's state. That its arcana have no cooldown left each screen does by itself, as the host's game does.
        private static void Refresh(Mirror mirror, Player wizard)
        {
            mirror.Glow = SignatureZone.ManaGlow(wizard);
            wizard.ResetPlayerCooldowns(true);
        }

        private static void Restore(Mirror mirror)
        {
            if (mirror.Glow != null) Object.Destroy(mirror.Glow);
            Plugin.Log.LogInfo($"[Floor] The host did not confirm the pickup of drop {mirror.Drop.Id} ({mirror.Drop.Kind}); it is back.");
            SyncRecorder.LootTakenBack(mirror.Drop, Time.realtimeSinceStartup - mirror.PredictedOnClock);
            TakeAway(mirror);
            mirror.Item = null;
            mirror.Drop.RestX = mirror.LayAt.x;
            mirror.Drop.RestY = mirror.LayAt.y;
            mirror.Predicted = false;
            mirror.Refused = mirror.Quiet = true;
            mirror.Created = false;
#if DEBUG
            StatRestored++;
#endif
        }

        // What the game shows and plays when a wizard picks this up, without what it is worth.
        // False if there is nothing here to show it with.
        private static bool ShowPickup(Mirror mirror, int slot)
        {
            PickupItem? item = mirror.Item;
            Player? wizard = Wizard(slot);
            if (item == null || !item.gameObject.activeSelf || wizard == null) return false;
            Vector3 at = CloneDashes.TakesAt(wizard, item.transform.position);
            switch (mirror.Drop.Kind)
            {
                case FloorDropKind.Gold:
                    int value = ((Gold)item).value;
                    int debt = Player.goldDebtWallet.balance;
                    bool allForDebt = debt > value;
                    if (!allForDebt) value -= debt;
                    GoldCollected.SetValue(item, true);
                    item.transform.position = at;
                    if (value > 0) ShowNumber(value, Gold.goldTextColor, item.transform, 0.5f);
                    FriendSounds.Play(allForDebt ? "CoinDebt" : "Coin", wizard);
                    ((Animator)GoldAnim.GetValue(item)).Play("Pickup", -1, 0f);
                    return true;
                case FloorDropKind.Platinum:
                    PlatCollected.SetValue(item, true);
                    item.transform.position = at;
                    ShowNumber(1, Platinum.platinumColor, item.transform, 1f);
                    FriendSounds.Play("Gem", wizard);
                    ((Animator)PlatAnim.GetValue(item)).Play("Pickup", -1, 0f);
                    return true;
                case FloorDropKind.Health:
                    FriendSounds.Play("Powerup", wizard);
                    Glow(mirror, wizard);
#if DEBUG
                    StatOrbsTaken++;
#endif
                    break;
                case FloorDropKind.Mana:
                    FriendSounds.Play("Powerup", wizard);
                    Refresh(mirror, wizard);
                    break;
            }
            item.Disable();
            return true;
        }

        private static void ShowNumber(int value, Color color, Transform at, float scale) =>
            OverheadNumberPool.DisplayOverheadNumber("+" + value, at.position, color, OverheadNumber.defaultBorderColor,
                                                     at.position, at, scale, false, default, default);

        private static void PlaySound(string name) => SoundManager.PlayAudio(name, 1f, false, -1f, -1f);

        private static Player? Wizard(int slot)
        {
            var wizards = GameController.playerScripts;
            return wizards != null && slot >= 0 && slot < wizards.Length ? wizards[slot] : null;
        }

        // ---- the game's pickups; none of them runs on a guest ----

        private static bool CoinPrefix(PickupItem __instance, Collider2D __0)
        {
            if (!IsGuest) return true;
            if (__0.gameObject.CompareTag("Player") && (float)PickupDelay.GetValue(__instance) <= 0f) TouchedBy(__instance, __0);
            return false;
        }

        private static bool OrbPrefix(HealthPowerup __instance, Collider2D __0)
        {
            if (!IsGuest) return true;
            if (__0.gameObject.name != "AllyHurtBox") return false;
            Player? wizard = PickupSyncPatch.CollectorFromCollider(__0);
            if (wizard != null && (wizard.health.HealthPercentage < 1f || wizard.health.allowOverheal.CurrentValue))
                Touched(__instance, wizard.playerID);
            return false;
        }

        // __state: it lay there before this touch. The game gives it to whatever wizard touches it, but not to a clone.
        private static bool ManaPrefix(ManaPowerup __instance, Collider2D __0, out bool __state)
        {
            __state = __instance.gameObject.activeSelf;
            if (!IsGuest) return true;
            Player? wizard = __0.gameObject.CompareTag("Player") && __0.transform.parent != null ? __0.transform.parent.GetComponent<Player>() : null;
            if (wizard != null) Touched(__instance, wizard.playerID);
            return false;
        }

        private static void ManaPostfix(ManaPowerup __instance, Collider2D __0, bool __state)
        {
            if (Hosting && __state && !__instance.gameObject.activeSelf) Taken(__instance, __0.transform.parent.GetComponent<Player>());
        }

        // A relic that has to be picked up with a button only shows its prompt here.
        private static bool RelicStayPrefix(ItemDrop __instance, Collider2D __0)
        {
            if (!IsGuest || __instance.requireInteract) return true;
            if (__0.gameObject.CompareTag("Player")) TouchedBy(__instance, __0);
            return false;
        }

        private static bool InteractPrefix(PickupItem __instance, Player __0)
        {
            if (IsGuest)
            {
                if (__0 != null) Touched(__instance, __0.playerID);
                return false;
            }
            // A relic can still be refused; PickupSyncPatch tells when it was not.
            if (__instance is SkillDrop) Taken(__instance, __0);
            return true;
        }

        private static void TouchedBy(PickupItem item, Collider2D collider)
        {
            Player? wizard = PickupSyncPatch.OwnerOf(collider);
            if (wizard != null) Touched(item, wizard.playerID);
        }

        // ---- drops out of a guest's own menu or dialogue ----

        private static void MenuDropPrefix(Player ___player, Item ___selectedItem, out string? __state)
        {
            __state = IsGuest && ___player != null && ___player.playerID == NetManager.OwnSlot && ___selectedItem != null &&
                      ___player.inventory.ContainsItem(___selectedItem.ID) ? ___selectedItem.ID : null;
            MenuDrops = __state != null;
        }

        private static void MenuDropFinalizer(Player ___player, string? __state)
        {
            MenuDrops = false;
            if (__state != null && !___player.inventory.ContainsItem(__state))
                Request(new FloorRequest { Kind = FloorRequestKind.DropRelic, Relic = __state });
        }

        private static void DoctorPostfix(bool __0) =>
            Request(new FloorRequest { Kind = FloorRequestKind.Doctor, Arg = (byte)(__0 ? 1 : 0) });

        private static void BankerPostfix(bool __0)
        {
            if (__0) Request(new FloorRequest { Kind = FloorRequestKind.Banker });
        }

        internal static void PayTailor() => Request(new FloorRequest { Kind = FloorRequestKind.Tailor });

        private static void Request(FloorRequest request)
        {
            if (IsGuest) NetManager.SendMsg(MsgType.FloorLoot, FloorLootWire.WriteRequest(request));
        }

        // Host.
        private static void HostRequested(int slot, FloorRequest request)
        {
            Player? wizard = Wizard(slot);
            bool done = wizard != null && Fulfil(wizard, request);
            // The guest has paid on its own screen, and the purse here has not changed. GuestClaims takes the outfit's upgrade back.
            if (!done && request.Kind == FloorRequestKind.Tailor) GoldBalance.TellAgain();
            ThrottledLog.Info("floor request", $"[Floor] Slot {slot} asked for {request.Kind} {request.Arg}" +
                $"{ThrottledLog.Printable(request.Relic, 64)}: {(done ? "done" : "refused")}.", burst: 5);
        }

        private static bool Fulfil(Player wizard, FloorRequest request)
        {
            switch (request.Kind)
            {
                case FloorRequestKind.DropRelic:
                    return wizard.inventory.ContainsItem(request.Relic) && wizard.inventory.DropItem(request.Relic);

                case FloorRequestKind.Doctor:
                    var doctor = NpcNear<DoctorNpc>(wizard);
                    if (doctor == null || !FirstTime(wizard, doctor)) return false;
                    bool token = request.Arg == 1 && wizard.inventory.RemoveItem("TokenDoctor", false, true);
                    LootManager.DropHealth(doctor.transform.position, (int)DoctorOrbs.GetValue(doctor) + (token ? 2 : 0));
                    return true;

                case FloorRequestKind.Tailor:
                    var tailor = NpcNear<TailorNpc>(wizard);
                    if (tailor == null || Player.goldWallet.balance < OutfitUpgrade.GoldCost || !FirstTime(wizard, tailor)) return false;
                    Player.goldWallet.Withdraw(OutfitUpgrade.GoldCost);
                    wizard.health.CurrentHealthValue = Mathf.Max(1, wizard.health.CurrentHealthValue - OutfitUpgrade.HealthCost);
                    GuestClaims.TailorPaid(wizard.playerID);
                    return true;

                default: // Banker
                    var banker = NpcNear<BankerNpc>(wizard);
                    if (banker == null || !wizard.inventory.RemoveItem("TokenBanker", false, true)) return false;
                    LootManager.DropPlat(banker.transform.position, (int)BankerBonus.GetValue(banker));
                    return true;
            }
        }

        /// <summary>Host: the guest's wizard stands at a doctor who has not given it a relic yet.</summary>
        internal static bool DoctorGives(int slot)
        {
            Player? wizard = Wizard(slot);
            var doctor = wizard != null ? NpcNear<DoctorNpc>(wizard) : null;
            return doctor != null && _served.Add("relic/" + ServedKey(wizard!, doctor));
        }

        internal static bool BankerIsNew(int slot)
        {
            Player? wizard = Wizard(slot);
            var banker = wizard != null ? NpcNear<BankerNpc>(wizard) : null;
            return banker != null && !_served.Contains(ServedKey(wizard!, banker));
        }

        /// <summary>Host: a guest has given the banker at its side the gold.</summary>
        internal static void BankerPaid(int slot)
        {
            Player? wizard = Wizard(slot);
            var banker = wizard != null ? NpcNear<BankerNpc>(wizard) : null;
            if (banker != null) _served.Add(ServedKey(wizard!, banker));
        }

        /// <summary>Host: who on this floor has dealt with the wizard, for its player who comes back (RunWizard.Served).</summary>
        internal static byte WhoServed(Player wizard)
        {
            if (_served.Count == 0) return 0; // nearly always, and then the scene need not be searched
            bool Served(Npc npc) => _served.Contains(ServedKey(wizard, npc)) || _served.Contains("relic/" + ServedKey(wizard, npc));
            return (byte)((SceneLook.All<DoctorNpc>().Any(Served) ? RunWizard.ByDoctor : 0)
                | (SceneLook.All<BankerNpc>().Any(Served) ? RunWizard.ByBanker : 0));
        }

        /// <summary>Guest, back on the floor: a doctor who has forgotten would take another arcana, and the host grants no
        /// second relic for it.</summary>
        internal static void WereServed(byte by)
        {
            if ((by & RunWizard.ByDoctor) != 0)
                foreach (var doctor in Object.FindObjectsOfType<DoctorNpc>()) PrescriptionWritten.SetValue(doctor, true);
            if ((by & RunWizard.ByBanker) != 0)
                foreach (var banker in Object.FindObjectsOfType<BankerNpc>()) GoldTraded.SetValue(banker, true);
        }

        /// <summary>Guest: its trade did not count, so it may try once more.</summary>
        internal static void BankerTradesAgain()
        {
            foreach (var banker in Object.FindObjectsOfType<BankerNpc>()) GoldTraded.SetValue(banker, false);
        }

        /// <summary>Host: the wizard is gone for good. Whoever takes the place is new to everybody.</summary>
        internal static void ForgetWizard(int slot) =>
            _served.RemoveWhere(key => key.StartsWith(slot + "/", StringComparison.Ordinal) || key.StartsWith("relic/" + slot + "/", StringComparison.Ordinal));

        private static bool FirstTime(Player wizard, Npc npc) => _served.Add(ServedKey(wizard, npc));

        private static string ServedKey(Player wizard, Npc npc) => wizard.playerID + "/" + npc.GetInstanceID();

        internal static T? NpcNear<T>(Player wizard) where T : Npc
        {
            foreach (var npc in Object.FindObjectsOfType<T>())
                if (IsNear(npc, wizard)) return npc;
            return null;
        }

        internal static bool IsNear(Npc npc, Player wizard) => Distance(npc, wizard) <= npc.maxPlayerRange + NpcRangeSlack;

        private static float Distance(Npc npc, Player wizard) =>
            Vector2.Distance(npc.transform.position, wizard.transform.position);
    }
}
