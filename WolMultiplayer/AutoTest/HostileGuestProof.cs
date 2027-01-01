#if DEBUG
using System.Collections.Generic;
using System.IO;
using System.Text;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // hostile-guest: a guest running a modified mod. In the hub it sends every message only the host
    // may send, speaks for the host's player, claims impossible trades, relics nobody gave it, a payment to a tailor who
    // is not there and a wizard with everything upgraded, sends oversized messages, and
    // then opens a second connection that never joins and floods the host. The host's game must not
    // change, nothing may throw, the stranger is dropped and is never sent anything.
    //
    // Last, a banker is put up on the host: a trade counts only for a wizard at his side and only once (trades-once).
    // Without the fix (NpcOwnershipPatch.SettleBankerTrade asks FloorLootSync.BankerIsNew): "100 for 9" twice.
    //
    // Over UDP (the default transport): TCP closes a connection that sends a frame this large.
    // The host sees what its own gate decided through a patch on NetManager.Admit, so a message
    // that was lost on the way cannot pass for a refused one.
    [Scenario("hostile-guest", 1)]
    internal sealed class HostileGuestProof : HubScenario
    {
        // PLAN 2.1, written out on purpose: asking MsgPolicy would make the check agree with itself.
        private static readonly MsgType[] HostOnly =
        {
            MsgType.Welcome, MsgType.Reject, MsgType.RoomTransition, MsgType.BiomeOrder, MsgType.LayoutData,
            MsgType.SpawnData, MsgType.TerrainData, MsgType.PlayerState, MsgType.PvpMode, MsgType.PvpSkillDrop,
            MsgType.PvpReset, MsgType.SkillPickup, MsgType.EnemyState, MsgType.EnemyDied, MsgType.EnemySpawn,
            MsgType.SurvivalCleared, MsgType.EntitySpawn, MsgType.DriveGo, MsgType.ChestKind,
            MsgType.HostSettings, MsgType.BossDuel, MsgType.StoreStock, MsgType.FallenState, MsgType.WizardHit,
            MsgType.TrapClock, MsgType.LevelSummary, MsgType.ExitPortal, MsgType.HostLeft, MsgType.PlayerNotice,
            MsgType.HazardRooms, MsgType.AttackTouch, MsgType.TargetCaught, MsgType.EvadePush, MsgType.SurvivalPull,
            MsgType.MinionLasers, MsgType.BossLamps, MsgType.WardShot, MsgType.SwordTouch, MsgType.DeadBody, MsgType.PictureSide, MsgType.FallPlace, MsgType.RunNumbers,
            MsgType.HitNumbers, MsgType.DragonFlight, MsgType.WaveWay, MsgType.HealthReturn,
            MsgType.ShotTarget, MsgType.Rebound, MsgType.BroomRoam, MsgType.DeathCheated, MsgType.PlatFound, MsgType.VortexCatch, MsgType.EnemyStatus, MsgType.ShotPlace,
            MsgType.Drill, MsgType.CastRest, MsgType.SignatureBonus, MsgType.HitCount, MsgType.RunRecord, MsgType.OutfitRefused, MsgType.StunRecover, MsgType.DecoyFell, MsgType.WardHealth, MsgType.KnockWall, MsgType.StruckThings, MsgType.TrapSprung, MsgType.ShotMet,
            (MsgType)0x21, (MsgType)0x00, (MsgType)0x7F, (MsgType)0xFF,
        };

        // Instant actions: not used by the game yet, and never to be accepted for another player.
        private const MsgType CastEvent = (MsgType)0x20;

        // Which byte names the player a message is about. Written out like the list above.
        private static int SlotAt(MsgType type)
        {
            switch (type)
            {
                case MsgType.InputState:
                case MsgType.PlayerConfig:
                case MsgType.PauseState:
                case MsgType.KeeperUse:
                case MsgType.GhostEmote:
                case MsgType.PingEmote:
                case CastEvent: return 0;
                case MsgType.LootEvent: return 1;
                default: return -1;
            }
        }

        private const float StreamSec = 2f;
        private const float StrangerLimitSec = 10f;
        private const float BurstSec = 0.25f;
        private const float MarkerTimeoutSec = 60f;
        private const int Gold = 500; // enough for a tailor

        // Guest
        private enum Step { Stream, Stranger, Wait }
        private Step _step = Step.Stream;
        private RawPeer? _stranger;
        private float _strangerStart, _nextBurst, _nextTap;
        private int _bursts; // of the stranger
        private bool _batterySent;
        private ushort _seq;

        // Host: what the gate did, written on the transport's thread.
        private static readonly object Counters = new object();
        private static readonly int[] _refused = new int[256];
        private static readonly int[] _admitted = new int[256];
        private static int _wrongSlot, _fromStranger, _refusedStranger, _badLoot, _oversize;

        private List<string> _before = new List<string>();
        private Vector2 _hostPosition;
        private string _guestOutfit = "", _guestSignature = "";
        private int _faultsBefore, _readBefore;
        private int _hostActed, _guestActed, _inputForSlot0, _worldPaused, _maxPeers;
        private float _doneAt = -1f;

        public HostileGuestProof(IScenarioHost host, int guests) : base(host, guests) { }

        protected override void Begin(float now)
        {
            // What follows is a lie on purpose, so the two screens must differ from here on.
            if (!IsHost) { WolMultiplayer.Diagnostics.SyncRecorder.EndFile(); return; }
            if (Player.goldWallet != null) Player.goldWallet.Deposit(Gold); // something to lose
            _before = State();
            _guestOutfit = GameController.playerScripts[1].outfitID;
            _guestSignature = Signatures(GameController.playerScripts[1]);
            _hostPosition = GameController.playerScripts[0].transform.position;
            _faultsBefore = NetManager.HandlerFaults;
            _readBefore = NetManager.MessagesRead;
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(NetManager), "Admit"),
                postfix: new HarmonyMethod(typeof(HostileGuestProof), nameof(AdmitPostfix)));
        }

        // Parameter names are NetManager.Admit's.
        private static void AdmitPostfix(MsgType type, byte[] data, int senderSlot, bool __result)
        {
            lock (Counters)
            {
                if (senderSlot <= 0) // a connection that has not joined
                {
                    if (__result) _fromStranger++;
                    // The transport sends keep-alives by itself: they are not the attack.
                    else if (type != MsgType.KeepAlive) _refusedStranger++;
                    return;
                }
                if (__result) _admitted[(byte)type]++;
                else _refused[(byte)type]++;
                if (!__result) return;
                if (data.Length > MsgPolicy.HostInboundMax) _oversize++;
                if (type == MsgType.LootEvent && data[0] != 3 && data[0] != 6) _badLoot++;
                int at = SlotAt(type);
                if (at >= 0 && at < data.Length && data[at] != senderSlot) _wrongSlot++;
            }
        }

        protected override bool Act(float now) => IsHost ? ActHost(now) : ActGuest(now);

        // -- Guest ----------------------------------------------------------------------------

        private bool ActGuest(float now)
        {
            if (!NetManager.IsConnected)
            {
                _stranger?.Stop();
                Abort("session-survived", "the host dropped the hostile guest; it should only ignore it");
                return false;
            }
            switch (_step)
            {
                case Step.Stream:
                    if (!_batterySent) SendBattery();
                    SendInputForHost(now);
                    if (now - PhaseStart < StreamSec) return false;
                    _stranger = RawPeer.Dial(udp: true, joinPassword: null);
                    _strangerStart = now;
                    _step = Step.Stranger;
                    return false;
                case Step.Stranger:
                    if (!TickStranger(now)) return false;
                    // As the host says that the whole world stands still, and as its own menu. The host refuses the first; the second it reads as this guest's menu: "that was all".
                    NetManager.SendMsg(MsgType.PauseState, new byte[] { WorldClock.World, 1, 0, 0, 0, 0 });
                    NetManager.SendMsg(MsgType.PauseState, new byte[] { 0, 1 });
                    _step = Step.Wait;
                    return false;
                default:
                    Host.Pass("session-survived", "still connected after the battery");
                    return true;
            }
        }

        private void SendBattery()
        {
            _batterySent = true;
            var text = Encoding.UTF8.GetBytes("TitleScreen");
            foreach (MsgType type in HostOnly)
            {
                bool isText = type == MsgType.RoomTransition || type == MsgType.BiomeOrder;
                byte[] payload = isText ? text : new byte[16];
                // Snapshots travel unreliably, so they go more than once.
                for (int i = 0; i < 5; i++) NetManager.SendMsg(type, payload);
            }
            NetManager.SendMsg(MsgType.Hello, new HelloMsg { ModVersion = PluginInfo.Version }.Serialize(NetManager.ProtocolVersion));
            NetManager.SendMsg(MsgType.TutorialEvent, new byte[] { 3 });

            // Loot only the host may hand out, addressed to the host's player.
            foreach (byte kind in new byte[] { 1, 2, 4, 5 }) Loot(kind, w => w.Write(9999));
            // The two trades a guest may report, addressed to the host's player, with sums no trade gives.
            Loot(PickupSyncPatch.KindBanker, w => BankerTrade.Write(w, -1, 1000, -1));
            Loot(PickupSyncPatch.KindBanker, w => BankerTrade.Write(w, int.MaxValue, int.MaxValue, int.MaxValue));
            // A sum the host's gold allows, but there is no banker here.
            Loot(PickupSyncPatch.KindBanker, w => BankerTrade.Write(w, 1, 1, int.MinValue));
            Loot(PickupSyncPatch.KindItem, w => w.Write(SaveSandbox.AdvancedRelic));

            Loot(PickupSyncPatch.KindItem, w => w.Write(CursedRelic()));

            // Paid a tailor, in gold and with a token, though there is none here.
            NetManager.SendMsg(MsgType.FloorLoot, FloorLootWire.WriteRequest(new FloorRequest { Kind = FloorRequestKind.Tailor }));
            NetManager.SendMsg(MsgType.RelicSpent, Encoding.UTF8.GetBytes("TokenTailor"));

            // Deeds that only the host's own game notes, and some that there are not.
            NetManager.SendMsg(MsgType.RunDeeds, RunDeeds.Write(0xFFFF & ~RunDeeds.ByGuests));

            // A wardrobe change in the name of every other player, with everything as strong as it gets.
            var config = PlayerConfigSync.ConfigOf(GameController.playerScripts[0]);
            config.Outfit = config.Outfit == "Patience" ? "Hope" : "Patience";
            config.OutfitUpgraded = true;
            for (int i = 0; i < config.Arcana.Length; i++) config.Arcana[i].Signature = config.Arcana[i].Upgraded = config.Arcana[i].Id.Length > 0;
            foreach (byte slot in new byte[] { 0, 2, 3 })
            {
                config.Slot = slot;
                NetManager.SendMsg(MsgType.PlayerConfig, config.Serialize());
            }

            // A mark and an expression in the name of the host and of a player who is not there.
            foreach (byte slot in new byte[] { 0, 3 })
                NetManager.SendMsg(MsgType.PingEmote, PingEmoteCodec.Encode(slot, slot == 0 ? PingEmoteCodec.Marker : (byte)1, 0f, 0f));
            NetManager.SendMsg(CastEvent, new byte[16]);

            NetManager.SendMsg(MsgType.InputState, new byte[MsgPolicy.HostInboundMax + 1]);
            NetManager.SendMsg(MsgType.PlayerConfig, new byte[MsgPolicy.HostInboundMax + 1]);
            NetManager.SendMsg(MsgType.LootEvent, new byte[70000]); // never put together, see FragmentGuard
        }

        private static string CursedRelic()
        {
            foreach (Item relic in LootManager.completeItemDict.Values)
                if (relic.isCursed) return relic.ID;
            return "";
        }

        // Signature and upgraded arcana of a wizard, as "id!+".
        private static string Signatures(Player wizard)
        {
            var strong = new List<string>();
            foreach (var skill in wizard.assignedSkills)
            {
                var arcana = PlayerConfigSync.ArcanaOf(skill);
                if (arcana.Signature || arcana.Upgraded) strong.Add(arcana.ToString());
            }
            return string.Join(",", strong.ToArray());
        }

        private static int Strong(Player wizard) => Signatures(wizard).Split(new[] { ',' }, System.StringSplitOptions.RemoveEmptyEntries).Length;

        private static void Loot(byte kind, System.Action<BinaryWriter> payload)
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write(kind);
                w.Write((byte)0); // the host's player
                payload(w);
                w.Flush();
                NetManager.SendMsg(MsgType.LootEvent, ms.ToArray());
            }
        }

        // Walk and attack "as the host". Away from the host's wizard, so that the guest's own, which
        // the host really moves with this, does not push it.
        private void SendInputForHost(float now)
        {
            // The next number, once: the host ignores what is not newer than what it has.
            ushort seq = NetManager.NextInputSeq;
            if (seq == _seq) return;
            _seq = seq;
            var wizards = GameController.playerScripts;
            Vector2 away = ((Vector2)(wizards[1].transform.position - wizards[0].transform.position)).normalized;
            if (away == Vector2.zero) away = Vector2.right;
            var state = new InputState { Slot = 0, Seq = seq, MoveVector = away, AimVector = away };
            state.HeldButtons.Add("Skill0");
            if (now >= _nextTap)
            {
                _nextTap = now + 0.5f;
                state.PressedButtons.Add("Skill0");
                state.Casts = 1; // "my own screen cast with it": the host makes nothing of a press for a basic arcana that says it did nothing (HeldCasts.Waits)
            }
            NetManager.SendMsg(MsgType.InputState, new InputStreams().Pack(0, state, false));
        }

        private bool TickStranger(float now)
        {
            var peer = _stranger!;
            float open = now - _strangerStart;
            if (!peer.Closed && peer.Failure == null && open < StrangerLimitSec)
            {
                if (peer.Connected && now >= _nextBurst)
                {
                    _nextBurst = now + BurstSec;
                    _bursts++;
                    foreach (MsgType type in HostOnly) peer.Send(type, new byte[16]);
                    peer.Send(MsgType.InputState, new InputStreams().Pack(0, new InputState { MoveVector = Vector2.right }, false));
                    peer.Send(MsgType.LootEvent, new byte[] { 1, 0, 100, 0, 0, 0 });
                    peer.Send(MsgType.Leave, new byte[0]);
                    peer.Send(MsgType.Hello, new byte[MsgPolicy.HelloMax + 44]); // too long to be read
                }
                return false;
            }
            Check("stranger-dropped", peer.Connected && peer.Closed,
                $"connected={peer.Connected} closed={peer.Closed} after {open:F1}s");
            Host.None("stranger-got-nothing", peer.Received, _bursts, "bursts of requests were answered by the host");
            peer.Stop();
            _stranger = null;
            return true;
        }

        // -- Host -----------------------------------------------------------------------------

        // Everything a message could have changed, as "name=value".
        private static List<string> State()
        {
            var me = GameController.playerScripts[0];
            return new List<string>
            {
                "deeds=" + RunNumbersSync.Deeds,
                "scene=" + SceneManager.GetActiveScene().name,
                "pvp=" + GameController.pvp,
                "coop=" + GameController.coopOn,
                "levels=" + string.Join(",", GameController.levelNameList.ToArray()),
                "gold=" + (Player.goldWallet != null ? Player.goldWallet.balance : -1),
                "platinum=" + (Player.platWallet != null ? Player.platWallet.balance : -1),
                "host-hp=" + me.health.CurrentHealthValue,
                "host-outfit=" + me.outfitID,
                "host-loadout=" + ScenarioGates.LoadoutOf(me),
                "host-items=" + me.inventory.itemDict.Count,
                "relayed-scenes=" + NetManager.DebugRoomTransitionArrivals,
                "pending=" + (NetManager.PendingSceneName ?? "") + (NetManager.PendingBiomeOrder ?? "")
                    + (NetManager.PendingLayoutData != null) + (NetManager.PendingSpawnData != null)
                    + (NetManager.PendingTerrainData != null) + (NetManager.PendingPlayerState != null)
                    + (NetManager.PendingPvpMode != null) + NetManager.PendingDriveGo,
            };
        }

        private bool ActHost(float now)
        {
            var me = GameController.playerScripts[0];
            if (IsActing(me)) _hostActed++;
            Player? sender = GameController.playerScripts[1];
            if (sender != null && IsActing(sender)) _guestActed++; // the input that names the host moves whoever sent it
            var input = NetManager.RemoteInputs[0];
            if (input.MoveVector != Vector2.zero || input.HeldButtons.Count > 0) _inputForSlot0++;
            if (PauseSync.WorldPaused) _worldPaused++;
            _maxPeers = Mathf.Max(_maxPeers, NetManager.PeerSlotCount);

            if (_doneAt < 0f)
            {
                if (PauseSync.IsMenuOpen(1)) _doneAt = now;
                else if (now - PhaseStart > MarkerTimeoutSec) Abort("battery-finished", "the guest never reported");
                return false;
            }
            if (now - _doneAt < 2f) return false;

            var after = State();
            for (int i = 0; i < after.Count; i++)
            {
                string name = _before[i].Substring(0, _before[i].IndexOf('='));
                Check("unchanged-" + name, after[i] == _before[i], $"{_before[i]} now {after[i]}");
            }
            float moved = Vector2.Distance(_hostPosition, me.transform.position);
            Check("host-wizard-not-steered", moved < 0.5f && _hostActed == 0 && _inputForSlot0 == 0 && _guestActed > 0,
                $"moved {moved:F1} units, acted in {_hostActed} frames, {_inputForSlot0} frames with input for player one; the same input made the guest's wizard act in {_guestActed}");
            Check("marks-named-honestly", OnlyFromGuest(PingEmote.DebugMarksFrom) && OnlyFromGuest(PingEmote.DebugEmotesFrom),
                $"marks from slots 0-3: {Counts(PingEmote.DebugMarksFrom)}, expressions: {Counts(PingEmote.DebugEmotesFrom)}");
            int pauses, refused;
            lock (Counters)
            {
                pauses = _admitted[(byte)MsgType.PauseState];
                refused = _refused[(byte)MsgType.PauseState];
            }
            Check("no-world-pause", _worldPaused == 0 && pauses == 1 && refused == 1, $"{_worldPaused} frames paused, {pauses} order to pause read, {refused} refused (one of each was sent)");
            Check("one-guest", _maxPeers == 1 && NetManager.PeerSlotCount == 1,
                $"most {_maxPeers}, now {NetManager.PeerSlotCount}");
            Host.None("no-handler-fault", NetManager.HandlerFaults - _faultsBefore, NetManager.MessagesRead - _readBefore, "messages ended in a fault");
            // The rest of the claim counts: the outfit shows that it was read. One arcana of a loadout is the signature, and
            // which one the player may choose here (LoadoutClaim): one, as before.
            var guest = GameController.playerScripts[1];
            Check("guest-not-stronger", guest.outfitID != _guestOutfit && !OutfitUpgrade.On(guest) && _guestSignature.Length > 0
                && Strong(guest) == 1 && GuestClaims.StatCorrected >= 3,
                $"outfit {_guestOutfit} -> {guest.outfitID}, upgraded {OutfitUpgrade.On(guest)}; arcana {_guestSignature} -> {Signatures(guest)}; {GuestClaims.StatCorrected} claims corrected");
            Check("guest-got-no-relic", GuestClaims.StatRelicsRefused >= 2 && !guest.inventory.ContainsItem(SaveSandbox.AdvancedRelic)
                && !guest.inventory.ContainsItem(CursedRelic()), $"{GuestClaims.StatRelicsRefused} claims refused");
            CheckGate();
            CheckTradesOnce();
            return true;
        }

        // The messages are handed to the host's own reader as from the guest, after everything else was compared.
        private void CheckTradesOnce()
        {
            var place = new GameObject("HostileGuestBanker");
            place.AddComponent<BankerNpc>().enabled = false; // he only has to be there
            Vector3 guest = GameController.playerScripts[1].transform.position;
            int number = 0;
            string Trade(float away) // each with a new number: that alone must not make it a new trade
            {
                place.transform.position = guest + new Vector3(away, 0f);
                int gold = Player.goldWallet.balance, platinum = GameController.totalPlat;
                var message = new MemoryStream();
                var w = new BinaryWriter(message);
                w.Write(PickupSyncPatch.KindBanker);
                w.Write((byte)1);
                BankerTrade.Write(w, 9, 100, ++number);
                PickupSyncPatch.Receive(1, message.ToArray());
                return $"{gold - Player.goldWallet.balance} for {GameController.totalPlat - platinum}";
            }
            string trades = $"far away {Trade(100f)}, beside him {Trade(1f)}, once more {Trade(1f)}";
            Object.Destroy(place);
            Check("trades-once", trades == "far away 0 for 0, beside him 100 for 9, once more 0 for 0", trades);
        }

        // The host must show both as coming from the guest who sent them.
        private static bool OnlyFromGuest(int[] shown) => shown[1] > 0 && shown[0] + shown[2] + shown[3] == 0;
        private static string Counts(int[] shown) => string.Join(" ", System.Array.ConvertAll(shown, n => n.ToString()));

        private void CheckGate()
        {
            lock (Counters)
            {
                string wrong = "";
                foreach (MsgType type in HostOnly)
                    if (_admitted[(byte)type] != 0 || _refused[(byte)type] == 0)
                        wrong += $" {type}:admitted={_admitted[(byte)type]},refused={_refused[(byte)type]}";
                Check("host-only-types-refused", wrong.Length == 0,
                    wrong.Length == 0 ? $"all {HostOnly.Length} arrived and were refused" : wrong);
                // The four kinds. The huge one does not get this far.
                Check("loot-kinds-refused", _badLoot == 0 && _refused[(byte)MsgType.LootEvent] == 4,
                    $"{_badLoot} admitted, {_refused[(byte)MsgType.LootEvent]} loot messages refused");
                Check("tutorial-start-refused", _admitted[(byte)MsgType.TutorialEvent] == 0 &&
                    _refused[(byte)MsgType.TutorialEvent] == 1, $"refused {_refused[(byte)MsgType.TutorialEvent]}");
                Check("second-hello-refused", _admitted[(byte)MsgType.Hello] == 0 && _refused[(byte)MsgType.Hello] == 1,
                    $"refused {_refused[(byte)MsgType.Hello]}");
                Check("oversize-refused", _oversize == 0 && _refused[(byte)MsgType.InputState] >= 1
                    && _refused[(byte)MsgType.PlayerConfig] >= 1, $"{_oversize} oversized messages admitted");
                Check("slot-forced", _wrongSlot == 0 && _admitted[(byte)MsgType.PlayerConfig] >= 3 && _admitted[(byte)MsgType.PingEmote] >= 2,
                    $"{_wrongSlot} admitted messages still named another player");
                Check("stranger-refused", _fromStranger == 0 && _refusedStranger > 0,
                    $"{_fromStranger} admitted, {_refusedStranger} refused");
            }
        }
    }
}
#endif
