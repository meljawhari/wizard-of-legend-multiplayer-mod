namespace WolMultiplayer.Network
{
    // Who sent a message, as seen by the receiver.
    internal enum Sender { PendingPeer, Guest, Host }

    // Which messages are accepted from whom (protocol v8). Pure functions without Unity,
    // BepInEx or Harmony types: the unit tests link this file. NetManager asks here before it
    // looks at any payload. A new MsgType needs a row in Allow, otherwise it is refused.
    internal static class MsgPolicy
    {
        internal const int HostInboundMax = 1024; // bytes, any guest message
        internal const int HelloMax = 256;

        internal static bool Allow(MsgType t, bool receiverIsHost, Sender from, int len, bool debugBuild)
        {
            if (len < 0) return false;
            if (receiverIsHost)
            {
                if (from == Sender.PendingPeer) return t == MsgType.Hello && len <= HelloMax;
                return from == Sender.Guest && len <= HostInboundMax && GuestMaySend(t, len);
            }
            return from == Sender.Host && HostMaySend(t, len, debugBuild);
        }

        private static bool GuestMaySend(MsgType t, int len)
        {
            switch (t)
            {
                case MsgType.KeepAlive:
                    return len == 0;
                case MsgType.Ping:
                case MsgType.Pong:
                    return ClockLengthOk(t, len);
                case MsgType.InputState:
                case MsgType.PlayerConfig:
                case MsgType.PvpChoice:
                case MsgType.LootEvent:
                case MsgType.Leave:
                case MsgType.TutorialEvent:
                case MsgType.PauseState:
                case MsgType.KeeperUse:
                case MsgType.GhostEmote:
                case MsgType.OwnTouch:
                case MsgType.SecondPress:
                case MsgType.DumpRequest:
                case MsgType.PingEmote:
                case MsgType.LobbyState:
                case MsgType.RunStateTaken:
                case MsgType.ArriveTogether:
                case MsgType.FloorLoot:
                case MsgType.CardShuffle:
                case MsgType.PlatinumBalance:
                case MsgType.CursedRelic:
                case MsgType.RelicSpent:
                case MsgType.PropBroken:
                case MsgType.GrassCut:
                case MsgType.HubChoice:
                case MsgType.RunDeeds:
                case MsgType.Greeters:
                    return true;
                default:
                    return false;
            }
        }

        private static bool HostMaySend(MsgType t, int len, bool debugBuild)
        {
            switch (t)
            {
                case MsgType.KeepAlive:
                    return len == 0;
                case MsgType.Ping:
                case MsgType.Pong:
                    return ClockLengthOk(t, len);
#if DEBUG
                case MsgType.DriveGo:
                    return debugBuild;
#endif
                case MsgType.InputState:
                case MsgType.RoomTransition:
                case MsgType.BiomeOrder:
                case MsgType.LayoutData:
                case MsgType.SpawnData:
                case MsgType.TerrainData:
                case MsgType.PlayerState:
                case MsgType.PvpMode:
                case MsgType.PvpSkillDrop:
                case MsgType.PvpReset:
                case MsgType.SkillPickup:
                case MsgType.PlayerConfig:
                case MsgType.PvpChoice:
                case MsgType.EnemyState:
                case MsgType.EnemyDied:
                case MsgType.EnemySpawn:
                case MsgType.SurvivalCleared:
                case MsgType.SurvivalPull:
                case MsgType.HazardRooms:
                case MsgType.AttackTouch:
                case MsgType.TargetCaught:
                case MsgType.MinionLasers:
                case MsgType.BossLamps:
                case MsgType.WardShot:
                case MsgType.AimRead:
                case MsgType.SwordTouch:
                case MsgType.DeadBody:
                case MsgType.PictureSide:
                case MsgType.ShotTarget:
                case MsgType.Rebound:
                case MsgType.BroomRoam:
                case MsgType.DeathCheated:
                case MsgType.PlatFound:
                case MsgType.VortexCatch:
                case MsgType.EnemyStatus:
                case MsgType.ShotPlace:
                case MsgType.Drill:
                case MsgType.SignatureBonus:
                case MsgType.RelicCount:
                case MsgType.HealthReturn:
                case MsgType.LastBlows:
                case MsgType.LetOff:
                case MsgType.CastRest:
                case MsgType.RingWay:
                case MsgType.FallPlace:
                case MsgType.OutfitRefused:
                case MsgType.StunRecover:
                case MsgType.DecoyFell:
                case MsgType.WardHealth:
                case MsgType.KnockWall:
                case MsgType.StruckThings:
                case MsgType.Greeters:
                case MsgType.TrapSprung:
                case MsgType.ShotMet:
                case MsgType.HubChoice:
                case MsgType.RunNumbers:
                case MsgType.Welcome:
                case MsgType.Reject:
                case MsgType.LootEvent:
                case MsgType.EntitySpawn:
                case MsgType.TutorialEvent:
                case MsgType.PauseState:
                case MsgType.KeeperUse:
                case MsgType.GhostEmote:
                case MsgType.SecondPress:
                case MsgType.DumpRequest:
                case MsgType.ChestKind:
                case MsgType.HostSettings:
                case MsgType.BossDuel:
                case MsgType.StoreStock:
                case MsgType.CardShuffle:
                case MsgType.PlatinumBalance:
                case MsgType.CursedRelic:
                case MsgType.EvadePush:
                case MsgType.PropBroken:
                case MsgType.GrassCut:
                case MsgType.PingEmote:
                case MsgType.FallenState:
                case MsgType.WizardHit:
                case MsgType.HitNumbers:
                case MsgType.DragonFlight:
                case MsgType.WaveWay:
                case MsgType.TrapClock:
                case MsgType.Music:
                case MsgType.ArcanaRest:
                case MsgType.StandingThings:
                case MsgType.HitCount:
                case MsgType.RunRecord:
                case MsgType.LevelSummary:
                case MsgType.ExitPortal:
                case MsgType.LobbyState:
                case MsgType.HostLeft:
                case MsgType.PlayerNotice:
                case MsgType.ArriveTogether:
                case MsgType.FloorLoot:
                    return true;
                default: // Hello, Leave, unknown bytes
                    return false;
            }
        }

        // Ping carries the sender's clock; Pong returns it together with the responder's.
        private static bool ClockLengthOk(MsgType t, int len) =>
            len == (t == MsgType.Pong ? 16 : 8);

        // The part of the table that needs the payload's first byte. Only for messages that
        // already passed Allow.
        internal static bool AllowPayload(MsgType t, bool receiverIsHost, byte[] data, bool debugBuild)
        {
            switch (t)
            {
                case MsgType.PvpChoice:
                    return data.Length >= 1 && data[0] <= 1;
                case MsgType.LootEvent:
                    // Guests get every kind; PickupSyncPatch drops the ones it does not know.
                    if (!receiverIsHost) return true;
                    if (data.Length < 2) return false;
                    return data[0] == 3 || data[0] == 6 || data[0] == 14 || data[0] == 17 || data[0] == 18 // own item, banker trade, relic's roll, talk with the doctor, a shop's answer
                        || (debugBuild && data[0] >= 7 && data[0] <= 9); // test signals
                case MsgType.PauseState:
                    // A guest says only whether its own menu is open. The word about the world is longer and the host's alone.
                    return data.Length == 2 || !receiverIsHost && data.Length == WorldClock.Bytes && data[0] == WorldClock.World;
                case MsgType.TutorialEvent:
                    if (data.Length < 1) return false;
                    return data[0] == 1 || (receiverIsHost ? data[0] == 2 : data[0] == 3 || data[0] == 4);
                default:
                    return true;
            }
        }

        // The host re-sends an accepted message to every slotted peer except the sender.
        internal static bool HostForwards(MsgType t)
        {
            switch (t)
            {
                case MsgType.InputState:
                case MsgType.PlayerConfig:
                case MsgType.PvpChoice:
                case MsgType.LootEvent:
                case MsgType.TutorialEvent: // kind 1 only, see below
                case MsgType.PauseState:
                case MsgType.KeeperUse:
                case MsgType.GhostEmote:
                case MsgType.SecondPress:
                case MsgType.DumpRequest:
                    return true;
                default:
                    return false;
            }
        }

        internal static bool HostForwards(MsgType t, byte[] data) =>
            HostForwards(t) && (t != MsgType.TutorialEvent || (data.Length >= 1 && data[0] == 1));

        // Offset of the byte that names the player a message is about, or -1. The host
        // overwrites it with the sender's slot, so a guest can only speak for itself.
        internal static int SlotOffset(MsgType t)
        {
            switch (t)
            {
                case MsgType.InputState:
                case MsgType.PingEmote:
                case MsgType.PlayerConfig:
                case MsgType.PauseState:
                case MsgType.KeeperUse:
                case MsgType.GhostEmote:
                case MsgType.OwnTouch:
                case MsgType.SecondPress:
                    return 0;
                case MsgType.LootEvent:
                    return 1;
                default:
                    return -1;
            }
        }

        // A guest simulates its own player itself and ignores these when they name its slot.
        // LootEvent is not one of them: the host grants loot to every slot, the guest's included.
        internal static bool GuestIgnoresOwnSlot(MsgType t) => SlotOffset(t) == 0;
    }
}
