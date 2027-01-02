// The message authorization table (PLAN 2.1), written out by hand. A MsgType without a row fails.
using System;
using System.Collections.Generic;
using System.Linq;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class MsgPolicyTests
    {
        // type -> guest may send it, host may send it, host forwards it
        private static readonly Dictionary<MsgType, (bool Guest, bool Host, bool Forward)> Table =
            new Dictionary<MsgType, (bool, bool, bool)>
        {
            //                              guest  host   forwarded
            { MsgType.InputState,          (true,  true,  true) },
            { MsgType.RoomTransition,      (false, true,  false) },
            { MsgType.BiomeOrder,          (false, true,  false) },
            { MsgType.LayoutData,          (false, true,  false) },
            { MsgType.SpawnData,           (false, true,  false) },
            { MsgType.TerrainData,         (false, true,  false) },
            { MsgType.PlayerState,         (false, true,  false) },
            { MsgType.PvpMode,             (false, true,  false) },
            { MsgType.PvpSkillDrop,        (false, true,  false) },
            { MsgType.PvpReset,            (false, true,  false) },
            { MsgType.SkillPickup,         (false, true,  false) },
            { MsgType.PlayerConfig,        (true,  true,  true) },
            { MsgType.PvpChoice,           (true,  true,  true) },
            { MsgType.Ping,                (true,  true,  false) },
            { MsgType.Pong,                (true,  true,  false) },
            { MsgType.EnemyState,          (false, true,  false) },
            { MsgType.EnemyDied,           (false, true,  false) },
            { MsgType.EnemySpawn,          (false, true,  false) },
            { MsgType.SurvivalCleared,     (false, true,  false) },
            { MsgType.SurvivalPull,        (false, true,  false) },
            { MsgType.Hello,               (false, false, false) }, // pending peers only
            { MsgType.Welcome,             (false, true,  false) },
            { MsgType.Reject,              (false, true,  false) },
            { MsgType.LootEvent,           (true,  true,  true) },
            { MsgType.DriveGo,             (false, true,  false) }, // DEBUG builds only
            { MsgType.Leave,               (true,  false, false) },
            { MsgType.EntitySpawn,         (false, true,  false) },
            { MsgType.TutorialEvent,       (true,  true,  true) },
            { MsgType.PauseState,          (true,  true,  true) },
            { MsgType.KeeperUse,           (true,  true,  true) },
            { MsgType.GhostEmote,          (true,  true,  true) },
            { MsgType.SecondPress,         (true,  true,  true) },
            { MsgType.OwnTouch,            (true,  false, false) },
            { MsgType.DumpRequest,         (true,  true,  true) },
            { MsgType.ChestKind,           (false, true,  false) },
            { MsgType.HostSettings,        (false, true,  false) },
            { MsgType.KeepAlive,           (true,  true,  false) },
            { MsgType.BossDuel,            (false, true,  false) },
            { MsgType.PingEmote,           (true,  true,  false) }, // its handler forwards, after the rate limit
            { MsgType.FallenState,         (false, true,  false) },
            { MsgType.LobbyState,          (true,  true,  false) },
            { MsgType.HostLeft,            (false, true,  false) },
            { MsgType.WizardHit,           (false, true,  false) },
            { MsgType.TrapClock,           (false, true,  false) },
            { MsgType.Music,               (false, true,  false) },
            { MsgType.ArcanaRest,          (false, true,  false) },
            { MsgType.StandingThings,      (false, true,  false) },
            { MsgType.HitCount,            (false, true,  false) },
            { MsgType.RunRecord,           (false, true,  false) },
            { MsgType.RunStateTaken,       (true,  false, false) },
            { MsgType.RelicSpent,          (true,  false, false) },
            { MsgType.PlayerNotice,        (false, true,  false) },
            { MsgType.StoreStock,          (false, true,  false) },
            { MsgType.LevelSummary,        (false, true,  false) },
            { MsgType.ExitPortal,          (false, true,  false) },
            { MsgType.FloorLoot,           (true,  true,  false) },
            { MsgType.ArriveTogether,      (true,  true,  false) },
            { MsgType.CardShuffle,         (true,  true,  false) },
            { MsgType.PlatinumBalance,     (true,  true,  false) },
            { MsgType.CursedRelic,         (true,  true,  false) },
            { MsgType.EvadePush,           (false, true,  false) },
            { MsgType.PropBroken,          (true,  true,  false) },
            { MsgType.HazardRooms,         (false, true,  false) },
            { MsgType.GrassCut,            (true,  true,  false) },
            { MsgType.AttackTouch,         (false, true,  false) },
            { MsgType.TargetCaught,         (false, true,  false) },
            { MsgType.MinionLasers,        (false, true,  false) },
            { MsgType.BossLamps,           (false, true,  false) },
            { MsgType.WardShot,            (false, true,  false) },
            { MsgType.AimRead,             (false, true,  false) },
            { MsgType.SwordTouch,          (false, true,  false) },
            { MsgType.DeadBody,            (false, true,  false) },
            { MsgType.PictureSide,         (false, true,  false) },
            { MsgType.ShotPlace,           (false, true,  false) },
            { MsgType.Drill,               (false, true,  false) },
            { MsgType.HitNumbers,          (false, true,  false) },
            { MsgType.DragonFlight,        (false, true,  false) },
            { MsgType.WaveWay,             (false, true,  false) },
            { MsgType.ShotTarget,          (false, true,  false) },
            { MsgType.Rebound,             (false, true,  false) },
            { MsgType.EnemyStatus,         (false, true,  false) },
            { MsgType.BroomRoam,           (false, true,  false) },
            { MsgType.DeathCheated,        (false, true,  false) },
            { MsgType.PlatFound,           (false, true,  false) },
            { MsgType.SignatureBonus,      (false, true,  false) },
            { MsgType.RelicCount,          (false, true,  false) },
            { MsgType.HealthReturn,        (false, true,  false) },
            { MsgType.LastBlows,           (false, true,  false) },
            { MsgType.LetOff,              (false, true,  false) },
            { MsgType.CastRest,            (false, true,  false) },
            { MsgType.RingWay,             (false, true,  false) },
            { MsgType.VortexCatch,         (false, true,  false) },
            { MsgType.FallPlace,           (false, true,  false) },
            { MsgType.OutfitRefused,       (false, true,  false) },
            { MsgType.StunRecover,         (false, true,  false) },
            { MsgType.DecoyFell,           (false, true,  false) },
            { MsgType.WardHealth,          (false, true,  false) },
            { MsgType.KnockWall,           (false, true,  false) },
            { MsgType.StruckThings,        (false, true,  false) },
            { MsgType.TrapSprung,          (false, true,  false) },
            { MsgType.ShotMet,             (false, true,  false) },
            { MsgType.HubChoice,           (true,  true,  false) },
            { MsgType.RunDeeds,            (true,  false, false) },
            { MsgType.Greeters,            (true,  true,  false) },
            { MsgType.RunNumbers,          (false, true,  false) },
        };

        private static readonly int[] Lengths =
            { -1, 0, 1, 7, 8, 9, 15, 16, 17, 255, 256, 257, 1023, 1024, 1025, 16 * 1024 * 1024, int.MaxValue };

        private static bool Expected(MsgType t, bool receiverIsHost, Sender from, int len, bool debug)
        {
            if (len < 0 || !Table.TryGetValue(t, out var row)) return false;
            bool clock = t == MsgType.Ping ? len == 8
                       : t == MsgType.Pong ? len == 16
                       : t == MsgType.KeepAlive ? len == 0
                       : true;
            if (receiverIsHost)
            {
                if (from == Sender.PendingPeer) return t == MsgType.Hello && len <= 256;
                return from == Sender.Guest && row.Guest && len <= 1024 && clock;
            }
            return from == Sender.Host && row.Host && clock && (debug || t != MsgType.DriveGo);
        }

        // Every byte value x receiver x sender x length x build. A Pong of 8 bytes is left to
        // EightBytePong below.
        [Test]
        private static void FullTable()
        {
            foreach (MsgType t in Enum.GetValues(typeof(MsgType)))
                T.Check(Table.ContainsKey(t), $"MsgType.{t} has no row");

            for (int code = 0; code < 256; code++)
            {
                var t = (MsgType)code;
                foreach (bool toHost in new[] { true, false })
                    foreach (Sender from in Enum.GetValues(typeof(Sender)))
                        foreach (bool debug in new[] { true, false })
                            foreach (int len in Lengths)
                            {
                                if (t == MsgType.Pong && len == 8) continue;
                                bool want = Expected(t, toHost, from, len, debug);
                                bool got = MsgPolicy.Allow(t, toHost, from, len, debug);
                                if (want != got)
                                    T.Check(false, $"Allow(0x{code:X2} {t}, host={toHost}, {from}, {len}, debug={debug}) = {got}");
                                else T.Checks++;
                            }
                T.Equal(Table.TryGetValue(t, out var row) && row.Forward, MsgPolicy.HostForwards(t), $"0x{code:X2} forwarded");
            }
        }

        // PLAN 2.1: a Pong is 16 bytes in v8. The 8 byte form only exists until W1-A sends 16.
        [Test]
        private static void EightBytePong()
        {
#if MERGED_W1A
            const bool merged = true;
#else
            const bool merged = false;
#endif
            bool accepted = MsgPolicy.Allow(MsgType.Pong, true, Sender.Guest, 8, false) ||
                            MsgPolicy.Allow(MsgType.Pong, false, Sender.Host, 8, false);
            T.Pending(accepted, merged, "MsgPolicy still accepts an 8 byte Pong (MsgPolicy.ClockLengthOk)");
        }

        [Test]
        private static void PayloadRules()
        {
            for (int kind = 0; kind < 256; kind++)
            {
                var loot = new byte[] { (byte)kind, 1 };
                bool real = kind == 3 || kind == 6 || kind == 14 || kind == 17 || kind == 18, test = kind >= 7 && kind <= 9;
                T.Equal(real, MsgPolicy.AllowPayload(MsgType.LootEvent, true, loot, false), $"loot {kind} to host, Release");
                T.Equal(real || test, MsgPolicy.AllowPayload(MsgType.LootEvent, true, loot, true), $"loot {kind} to host, Debug");
                T.Check(MsgPolicy.AllowPayload(MsgType.LootEvent, false, loot, false), $"loot {kind} to guest");
                var one = new byte[] { (byte)kind };
                foreach (bool toHost in new[] { true, false })
                    T.Equal(kind <= 1, MsgPolicy.AllowPayload(MsgType.PvpChoice, toHost, one, false), $"PvpChoice {kind}, host={toHost}");
                T.Equal(kind == 1 || kind == 2, MsgPolicy.AllowPayload(MsgType.TutorialEvent, true, one, false), $"Tutorial {kind} to host");
                T.Equal(kind == 1 || kind == 3 || kind == 4, MsgPolicy.AllowPayload(MsgType.TutorialEvent, false, one, false), $"Tutorial {kind} to guest");
                T.Equal(kind == 1, MsgPolicy.HostForwards(MsgType.TutorialEvent, one), $"Tutorial {kind} forwarded");
            }
            var checkedTypes = new[] { MsgType.LootEvent, MsgType.PvpChoice, MsgType.TutorialEvent, MsgType.PauseState };
            foreach (var t in checkedTypes)
                foreach (bool toHost in new[] { true, false })
                    T.Equal(t == MsgType.LootEvent && !toHost, MsgPolicy.AllowPayload(t, toHost, new byte[0], true), $"empty {t}, host={toHost}");
            foreach (MsgType t in Enum.GetValues(typeof(MsgType)).Cast<MsgType>().Except(checkedTypes))
                T.Check(MsgPolicy.AllowPayload(t, true, new byte[0], false), t + " has no payload rule");
        }

        // hostile-guest 2026-12-30_23-00-49: since the world has a clock its word is 6 bytes long. One from a guest was let in, its first byte became the sender's slot, and the reader threw.
        [Test]
        private static void OnlyTheHostSpeaksForTheWorld()
        {
            var world = new WorldClock();
            world.Set(true, false, 1234);
            for (int length = 0; length <= 16; length++)
            {
                var menu = new byte[length];
                T.Equal(length == 2, MsgPolicy.AllowPayload(MsgType.PauseState, true, menu, false), $"{length} bytes to the host");
                T.Equal(length == 2, MsgPolicy.AllowPayload(MsgType.PauseState, false, menu, false), $"{length} bytes to a guest, of a wizard");
                if (length > 0) menu[0] = WorldClock.World;
                T.Equal(length == 2, MsgPolicy.AllowPayload(MsgType.PauseState, true, menu, false), $"{length} bytes to the host, of the world");
            }
            T.Check(!MsgPolicy.AllowPayload(MsgType.PauseState, true, world.Word(), false), "the word of the world from a guest");
            T.Check(MsgPolicy.AllowPayload(MsgType.PauseState, false, world.Word(), false), "the word of the world from the host");
        }

        [Test]
        private static void SlotBytes()
        {
            foreach (MsgType t in Enum.GetValues(typeof(MsgType)))
            {
                int want = t == MsgType.LootEvent ? 1
                    : t == MsgType.InputState || t == MsgType.PlayerConfig || t == MsgType.PauseState || t == MsgType.KeeperUse || t == MsgType.GhostEmote || t == MsgType.SecondPress || t == MsgType.OwnTouch || t == MsgType.PingEmote ? 0 : -1;
                T.Equal(want, MsgPolicy.SlotOffset(t), t + " slot offset");
                T.Equal(want == 0, MsgPolicy.GuestIgnoresOwnSlot(t), t + " own slot ignored");
            }
        }

        [Test]
        private static void JoinTargetNeverPrintsItsSecret()
        {
            foreach (JoinKind kind in Enum.GetValues(typeof(JoinKind)))
            {
                var target = new JoinTarget { Kind = kind, Address = "10.0.0.1", Port = 7890, JoinSecret = "hunter2" };
                T.Check(!target.Describe().Contains("hunter2"), kind + " leaks the secret");
            }
            T.Equal("10.0.0.1:7890", JoinTarget.Direct("10.0.0.1", 7890).Describe(), "direct");
        }
    }
}
