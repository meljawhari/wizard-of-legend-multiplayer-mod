using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The duel between the players after a tier boss. Vanilla decides it in
    // BossRoomEventHandler.HandlePvP, called every frame once the boss is gone: true = the duel
    // is on, false = open the exit. Online the host decides and the guests follow its orders:
    //   Fight  the countdown runs on every instance, then everybody can hurt everybody
    //   Over   fewer than two wizards stand; the losers lie for a moment, as in vanilla
    //   Exit   the losers are up again with the health they had before; chest and portal appear
    // Without a duel the host goes straight to Exit. Only wizards whose player is connected
    // count as standing, so a player who leaves loses at once and nobody waits for them.
    // With three or four players somebody may have fallen in the boss fight: they get up and take
    // part, with the health the next floor would have given them. With one wizard standing there
    // is no duel, as in vanilla. Deaths, revivals and health reach the guests through
    // PlayerState, friendly fire through PvpMode.
    //
    // The phase before those is Boss: the fight itself, for whoever joins in the middle of it
    // (BossFightJoin).
    [ModFeature]
    internal static class BossDuel
    {
        internal enum Phase : byte { None, Boss, Fight, Over, Exit }

        private const byte NoWinner = 255;
        private const float LosersLieSec = 1.5f;      // vanilla ActivateExitPortal
        private const float FallenHealthShare = 0.15f; // vanilla LoadLevel, for a dead co-op wizard
        private const float GuestBossLimitSec = 3f;
        private const float FallbackSpotDistance = 3f;

        private sealed class Order
        {
            public Phase Phase;
            public byte Winner; // phase Boss: what there is to see of the fight
            public Vector3[]? Spots; // null for a player who joined during the duel
            public float ReceivedAt;
        }

        internal static Phase Current { get; private set; }
        internal static bool CountingDown { get; private set; }
        internal static int Winner => _winner == NoWinner ? -1 : _winner; // slot, -1 = nobody

        private static byte _winner = NoWinner;
        private static byte _fight; // host, phase Boss
        private static Vector3[]? _spots;
        private static Coroutine? _countdown;
        private static bool _countdownFailed;
        private static bool _bellRang; // guest: on the host, of the duel that was called last
#if DEBUG
        /// <summary>For the test: the title "fight" is there and its end is waited for; since when the host's bell was known here (unscaled time, 0 = not yet).</summary>
        internal static bool TitleWaits { get; private set; }
        internal static float BellKnownAt { get; private set; }
#endif
        private static float _losersUpAt;
        private static readonly int[] _healthBefore = new int[NetManager.MaxSlots];
        private static Order? _order; // guest: received, not carried out yet
        private static readonly bool[] _healsSoon = new bool[NetManager.MaxSlots]; // guest: was hurt as the duel was called

        private static bool Following => NetManager.IsConnected && !NetManager.IsHost;

        private static void Init(ConfigFile cfg)
        {
            NetManager.Handle(MsgType.BossDuel, OnOrder);
            Pump.Add(655, "boss duel", () => Follow());
            WorldReplay.Served += (connId, slot) => SendTo(slot);
        }

        private static void Patch(Harmony h)
        {
            h.Patch(AccessTools.Method(typeof(BossRoomEventHandler), "HandlePvP"),
                prefix: new HarmonyMethod(typeof(BossDuel), "HandlePvPPrefix"));
            h.Patch(AccessTools.Method(typeof(Health), "RestoreHealth"), postfix: new HarmonyMethod(typeof(BossDuel), nameof(AlreadyHealed)));
        }

        // The countdown heals everybody, with a sound. On a guest the health of the host is often there first, so that there is
        // nothing left to heal, and the game then says nothing.
        private static void AlreadyHealed(Player ___playerEntity, int ___healRestoreAmount)
        {
            if (!CountingDown || !Following || ___playerEntity == null || !_healsSoon[___playerEntity.playerID]) return;
            _healsSoon[___playerEntity.playerID] = false;
            if (___healRestoreAmount > 0) return;
            FriendSounds.Play("Heal", ___playerEntity, 1f);
            FriendSounds.Play("FullHealth", ___playerEntity);
        }

        private static void OnSceneLoaded(string scene)
        {
            if (Current == Phase.None) return;
            Leave();
            if (!Following) Announce(Phase.None);
        }

        private static void ForgetGone()
        {
            if (_room == null) _room = null; // Unity's null: it went with its floor, and named here it would stay in memory with the wizards in it
        }

        private static void OnSessionEnd()
        {
            _order = null;
            if (Current == Phase.Boss) Current = Phase.None; // whoever is left plays on as in vanilla
            _bellRang = false; // a countdown that still runs ends by its own clock
#if DEBUG
            TitleWaits = false;
            BellKnownAt = 0f;
#endif
        }

        private static bool HandlePvPPrefix(BossRoomEventHandler __instance, ref bool __result)
        {
            if (!NetManager.SessionActive && Current == Phase.None) return true;
            if (!Following)
            {
                try { Lead(__instance); }
                catch (Exception e)
                {
                    // Whatever went wrong, the way out of the room must open.
                    Plugin.Log.LogError($"[BossDuel] Ended early: {e}");
                    StopCountdown(__instance);
                    OpenExit();
                }
            }
            __result = Current != Phase.Exit;
            return false;
        }

        // -- Host ------------------------------------------------------------------------------

        // Every frame in a boss room. Nobody is told of the first intro: it starts by itself everywhere.
        internal static void TellFight(byte fight)
        {
            if (Current > Phase.Boss || fight == (Current == Phase.Boss ? _fight : BossFightJoin.Nothing)) return;
            _fight = fight;
            Announce(Phase.Boss);
        }

        private static void Lead(BossRoomEventHandler room)
        {
            switch (Current)
            {
                case Phase.None:
                case Phase.Boss:
                    _winner = NoWinner;
                    if (DuelWanted()) Begin(room);
                    else OpenExit();
                    break;
                case Phase.Fight:
                    int standing = Standing(out byte last);
                    if (standing >= 2 && !_countdownFailed) return;
                    // Somebody left before the fight began, so nobody won it.
                    _winner = standing == 1 && !CountingDown && !_countdownFailed ? last : NoWinner;
                    StopCountdown(room);
                    _losersUpAt = Time.time + LosersLieSec;
                    ShowEnd();
                    Announce(Phase.Over);
                    break;
                case Phase.Over:
                    if (Time.time < _losersUpAt) return;
                    RestoreWizards();
                    OpenExit();
                    break;
            }
        }

        private static bool DuelWanted() =>
            GameController.coopOn && !Level.isBossRushMode
            && !Inventory.EitherPlayerHasItem(BuffWithFriendship.staticID)
            && Standing(out _) >= 2;

        private static int Standing(out byte last)
        {
            int count = 0;
            last = NoWinner;
            var wizards = GameController.playerScripts;
            for (int slot = 0; slot < wizards.Length; slot++)
            {
                if (wizards[slot] == null || wizards[slot].IsDead) continue;
                if (slot > 0 && !NetManager.IsSlotConnected(slot)) continue;
                count++;
                last = (byte)slot;
            }
            return count;
        }

        private static void Begin(BossRoomEventHandler room)
        {
            Array.Clear(_healthBefore, 0, _healthBefore.Length);
            foreach (var wizard in GameController.activePlayers)
            {
                if (wizard.IsDead) wizard.ResetPlayer(false, false, true, true, FallenHealthShare);
                _healthBefore[wizard.playerID] = wizard.health.CurrentHealthValue;
            }
            _spots = FindSpots(room);
            StartFight(room, _spots);
            Announce(Phase.Fight);
        }

        // Vanilla has places for two. The others stand across, between them, so that the middle
        // (where the camera goes) stays the same.
        private static Vector3[] FindSpots(BossRoomEventHandler room)
        {
            Vector3 left, right;
            if (room.playerPvpStartLoc != null && room.playerPvpStartLoc.Length >= 2)
            {
                left = room.playerPvpStartLoc[0];
                right = room.playerPvpStartLoc[1];
            }
            else
            {
                left = BossSpawn(room) + Vector3.left * FallbackSpotDistance;
                right = BossSpawn(room) + Vector3.right * FallbackSpotDistance;
            }
            Vector3 middle = (left + right) / 2f;
            Vector3 half = (right - left) / 2f;
            var across = new Vector3(-half.y, half.x, 0f);
            return new[] { left, right, FreeSpot(middle, across), FreeSpot(middle, -across) };
        }

        private static Vector3 FreeSpot(Vector3 middle, Vector3 offset)
        {
            for (float share = 1f; share > 0.2f; share -= 0.25f)
            {
                Vector3 wanted = middle + offset * share;
                Vector2 free = Entity.GetAvailableNearbyLocation(wanted, false, false);
                if (free == Vector2.zero) continue;
                if (Entity.HasLineOfSight(middle, free, offset.magnitude + 2f, ChaosCollisions.layerAllWall, false))
                    return new Vector3(free.x, free.y, middle.z);
            }
            return middle;
        }

        private static void RestoreWizards()
        {
            foreach (var wizard in GameController.activePlayers)
            {
                if (wizard.IsDead) wizard.ResetPlayer(false, false, true, true, FallenHealthShare);
                wizard.dotManager.RemoveAll(true); // still burning would now be deadly
                int before = _healthBefore[wizard.playerID];
                if (before > 0) wizard.health.CurrentHealthValue = before; // 0: joined during the duel
            }
        }

        private static void OpenExit()
        {
            LetGhostsAppear();
            if (GameController.pvp) GameController.TogglePvpMode(false); // relayed by PvpModePatch
            RunData.SetPvpWinner(Winner);
            Announce(Phase.Exit);
        }

        // -- Guest -----------------------------------------------------------------------------

        private static void OnOrder(int senderSlot, byte[] data)
        {
            var order = Read(data);
            order.ReceivedAt = Time.unscaledTime;
            if (order.Phase == Phase.Fight)
            {
                _bellRang = false;
#if DEBUG
                BellKnownAt = 0f;
#endif
                foreach (var wizard in GameController.activePlayers)
                    if (wizard != null) _healsSoon[wizard.playerID] = wizard.health.CurrentHealthValue < wizard.health.healthStat.ModifiedValue;
            }
            if (order.Phase != Phase.None) BossFightJoin.Hear(order.Phase == Phase.Boss ? order.Winner : BossForms.AllSaid);
            _order = order.Phase == Phase.None ? null : order;
            _rooms.Soon();
        }

        // An order can wait for the boss to be gone, and a search in every frame costs more the more is in the scene.
        private static readonly SharedSearch<BossRoomEventHandler> _rooms = new SharedSearch<BossRoomEventHandler>(() => UnityEngine.Object.FindObjectsOfType<BossRoomEventHandler>());
        private static BossRoomEventHandler? _room;

        private static void Follow()
        {
            if (_order == null || !Following || LoadingScreen.loading) return;
            if (_room == null)
            {
                _rooms.Frame(Time.unscaledTime);
                var found = _rooms.Look(Time.unscaledTime);
                if (found.Length == 0) return;
                _room = found[0];
            }
            var room = _room;
            if (_order.Phase == Phase.Boss)
            {
                if (!FloorLootSync.GuestFloorReady) return;
                byte fight = _order.Winner;
                _order = null;
                Enter(Phase.Boss);
                BossFightJoin.Follow(room, fight);
                return;
            }
            if (!BossIsGone(room, _order.ReceivedAt)) return;
            var order = _order;
            _order = null;

            _winner = order.Winner;
            if (order.Phase == Phase.Fight)
            {
                if (order.Spots != null) StartFight(room, order.Spots);
            }
            else
            {
                StopCountdown(room);
                LetGhostsAppear();
                if (order.Phase == Phase.Over) ShowEnd();
                // As the host in RestoreWizards. A wizard poisoned in the duel stayed green for 4.6 s more, without harm (playthrough-loop 2026-12-28_07-58-39, 2053.3 s).
                else if (order.Phase == Phase.Exit)
                    foreach (var wizard in GameController.activePlayers) wizard.dotManager.RemoveAll(true);
                RunData.SetPvpWinner(Winner);
            }
            Enter(order.Phase);
        }

        // The host's boss is gone, so this one must go too: it may still be talking, or this
        // player joined too late to have met it.
        private static bool BossIsGone(BossRoomEventHandler room, float orderedAt)
        {
            if ((bool)RoomField("bossDespawned").GetValue(room)) return true;
            var boss = RoomField("boss").GetValue(room) as Boss;
            var trigger = room.GetComponent<Collider2D>();
            bool neverCame = BossFightJoin.Waiting || (boss == null && trigger != null && trigger.enabled);
            if (!neverCame && Time.unscaledTime - orderedAt < GuestBossLimitSec) return false;

            Plugin.Log.LogInfo($"[BossDuel] Boss cleared to follow the host (met it: {!neverCame})");
            room.StopAllCoroutines();
            if (trigger != null) trigger.enabled = false;
            if (boss != null)
            {
                LeftLit.GoesOutWith(boss);
                UnityEngine.Object.Destroy(boss.gameObject);
            }
            GameUI.dialogManager.Deactivate(false);
            BossFightJoin.SpeechIsCut();
            if (!neverCame) GameController.PauseAllPlayers(false);
            foreach (string flag in new[] { "bossSpawned", "bossDefeated", "bossDespawned" })
                RoomField(flag).SetValue(room, true);
            return true;
        }

        private static FieldInfo RoomField(string name) => AccessTools.Field(typeof(BossRoomEventHandler), name);

        private static Vector3 BossSpawn(BossRoomEventHandler room) => (Vector3)RoomField("bossSpawnPosition").GetValue(room);

        // -- Both ------------------------------------------------------------------------------

        private static void StartFight(BossRoomEventHandler room, Vector3[] spots)
        {
            foreach (var ghost in GameController.ghosts)
                if (ghost != null) AccessTools.Field(typeof(Ghost), "queueDestroyGhost").SetValue(ghost.GetComponent<Ghost>(), true);
            room.playerPvpStartLoc = spots;
            _countdownFailed = false;
            CountingDown = true;
            _countdown = room.StartCoroutine(Countdown(room));
        }

        /// <summary>Guest: friendly fire is on. In the countdown that is the host's bell.</summary>
        internal static void HostsBell()
        {
            if (!Following || !CountingDown && _order?.Phase != Phase.Fight || _bellRang) return;
            _bellRang = true;
#if DEBUG
            BellKnownAt = Time.unscaledTime;
#endif
        }

        // The countdown runs by each game's own clock, 10 s long, and its last wait is for the picture of the title "fight" to be 0.8 through. A game that stood still over that moment seems to
        // find the next picture instead and to wait for 0.8 of that one (concluded from the times and the game's code, not seen): all wizards of one guest stood still for 0.7 s longer, its own too, while the others could strike it already
        // (playthrough-lightning 2026-12-29_20-55-26, 1067.4 s). So that wait has an end, and with the host's bell what is left of a guest's countdown goes by, one step in each picture.
        private static IEnumerator Countdown(BossRoomEventHandler room)
        {
            IEnumerator vanilla = room.StartPvP(); // ends with TogglePvpMode(true)
            bool title = false;
            var wait = new TitleWait();
            while (true)
            {
                bool more = false;
                if (title && Following)
                {
                    // The game's own next step could ring the bell before the host's.
#if DEBUG
                    TitleWaits = true;
#endif
                    if (wait.IsOver(_bellRang, true))
                    {
                        RingBell();
                        break;
                    }
                    yield return null;
                    wait.Passed(Time.unscaledDeltaTime);
                    continue;
                }
                try { more = vanilla.MoveNext(); }
                catch (Exception e)
                {
                    Plugin.Log.LogError($"[BossDuel] Countdown failed: {e}");
                    _countdownFailed = true;
                    FreeWizards();
                }
                if (!more) break;
                if (ReferenceEquals(vanilla.Current, Globals.waitForQuarter)) title = true; // the only one, right after the title came
                else if (title && vanilla.Current == null)
                {
#if DEBUG
                    TitleWaits = true;
#endif
                    if (wait.IsOver(_bellRang, false))
                    {
                        RingBell();
                        break;
                    }
                    yield return null;
                    wait.Passed(Time.deltaTime);
                    continue;
                }
                if (_bellRang) yield return null;
                else yield return vanilla.Current;
            }
            CountingDown = false;
#if DEBUG
            TitleWaits = false;
#endif
        }

        private static void StopCountdown(BossRoomEventHandler room)
        {
            if (!CountingDown) return;
            CountingDown = false;
            if (_countdown != null) room.StopCoroutine(_countdown);
            FreeWizards();
        }

        // All that StartPvP does after its last wait.
        private static void RingBell()
        {
            FreeWizards();
            SoundManager.PlayAudio("MetalBell", 1f, false, -1f, -1f);
            GameController.TogglePvpMode(true);
            ThrottledLog.Info("duel-bell", $"[BossDuel] The countdown ended by {(_bellRang ? "the host's bell" : "the clock")}", burst: 3);
        }

        // What the end of the countdown does, except for friendly fire.
        private static void FreeWizards()
        {
            foreach (var wizard in GameController.activePlayers) wizard.health.invulnerable = false;
            GameController.PauseAllPlayers(false);
            GameController.cameraController.disablePlayerTracking = false;
        }

        private static void ShowEnd()
        {
            if (_winner == NoWinner) return;
            TimeScaleController.StandardFreezeIntoEaseOutTimeScale();
            GameController.stageTitleUI.AnnounceVictory(null);
        }

        // The countdown turned them off. While friendly fire is on nobody leaves one anyway.
        private static void LetGhostsAppear()
        {
            foreach (var wizard in GameController.activePlayers) wizard.spawnGhostOnDeath = true;
        }

        // The scene was left. LoadLevel has already freed the camera and the wizards.
        private static void Leave()
        {
            bool unfinished = Current == Phase.Fight || Current == Phase.Over;
            Current = Phase.None;
            _countdown = null;
            if (CountingDown)
                foreach (var wizard in GameController.activePlayers) wizard.health.invulnerable = false;
            CountingDown = false;
            if (!unfinished) return;
            LetGhostsAppear();
            if (GameController.pvp && !Following) GameController.TogglePvpMode(false);
        }

        private static void Enter(Phase phase)
        {
            Current = phase;
            Plugin.Log.LogInfo($"[BossDuel] {(Following ? "guest" : "host")} {phase}, " +
                               $"winner {Winner}");
        }

        // -- Wire: [u8 phase][u8 winner, 255 = none; Boss: the fight], a new Fight also [4 x (f32 x, y, z)] --

        private static void Announce(Phase phase)
        {
            Enter(phase);
            if (NetManager.IsHost) NetManager.SendMsg(MsgType.BossDuel, Write(phase, phase == Phase.Fight ? _spots : null));
        }

        // Somebody who joined in this room.
        private static void SendTo(int slot)
        {
            if (Current == Phase.None)
            {
                var room = SceneLook.One<BossRoomEventHandler>();
                if (room == null || !BossFightJoin.HasBegun(room)) return;
                _fight = BossFightJoin.Nothing;
                Current = Phase.Boss;
            }
            NetManager.SendToSlot(slot, MsgType.BossDuel, Write(Current, null, joins: true));
        }

        private static byte[] Write(Phase phase, Vector3[]? spots, bool joins = false)
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write((byte)phase);
                w.Write(phase != Phase.Boss ? _winner : joins ? (byte)(_fight & ~BossForms.Intro) : _fight);
                if (spots != null)
                    foreach (var spot in spots) { w.Write(spot.x); w.Write(spot.y); w.Write(spot.z); }
                w.Flush();
                return ms.ToArray();
            }
        }

        private static Order Read(byte[] data)
        {
            const int withSpots = 2 + NetManager.MaxSlots * 12;
            if (data.Length != 2 && data.Length != withSpots) throw new InvalidDataException($"BossDuel of {data.Length} bytes");
            if (data[0] > (byte)Phase.Exit) throw new InvalidDataException($"BossDuel phase {data[0]}");
            if (data[0] == (byte)Phase.Boss)
            {
                if (data.Length != 2 || !BossForms.CanBe(data[1])) throw new InvalidDataException($"BossDuel fight {data[1]}");
            }
            else if (data[1] >= NetManager.MaxSlots && data[1] != NoWinner) throw new InvalidDataException($"BossDuel winner {data[1]}");
            var order = new Order { Phase = (Phase)data[0], Winner = data[1] };
            if (data.Length != withSpots) return order;
            order.Spots = new Vector3[NetManager.MaxSlots];
            for (int i = 0; i < order.Spots.Length; i++)
                order.Spots[i] = new Vector3(ReadFloat(data, 2 + i * 12), ReadFloat(data, 6 + i * 12), ReadFloat(data, 10 + i * 12));
            return order;
        }

        private static float ReadFloat(byte[] data, int at)
        {
            float value = BitConverter.ToSingle(data, at);
            if (float.IsNaN(value) || float.IsInfinity(value)) throw new InvalidDataException("BossDuel spot is not a number");
            return value;
        }
    }

    // Places on the way through a boss room that index an array of two (or of the number of
    // players) by player number, and stop the run for good when a third player is there or the
    // second one has left.
    [ModFeature]
    internal static class BossRoomSlots
    {
        private static void Patch(Harmony h)
        {
            h.Patch(AccessTools.Method(typeof(BossRoomEventHandler), "OnTriggerEnter2D"),
                transpiler: new HarmonyMethod(typeof(BossRoomSlots), "HealthPerSlot"));
        }

        // playerStartHealthValues = new int[activePlayers.Length], used by player number when the
        // boss room closes and again when the boss dies. Sized by playerScripts it always fits.
        private static IEnumerable<CodeInstruction> HealthPerSlot(IEnumerable<CodeInstruction> instructions)
        {
            var code = new List<CodeInstruction>(instructions);
            var active = AccessTools.Field(typeof(GameController), "activePlayers");
            int changed = 0;
            for (int i = 0; i + 1 < code.Count; i++)
            {
                if (code[i].opcode != OpCodes.Ldsfld || !Equals(code[i].operand, active) || code[i + 1].opcode != OpCodes.Ldlen) continue;
                code[i].operand = AccessTools.Field(typeof(GameController), "playerScripts");
                changed++;
            }
            if (changed != 1) Plugin.Log.LogError($"[BossDuel] Boss room health array: {changed} places found, expected 1");
            return code;
        }
    }
}
