namespace WolMultiplayer.Network
{
    // No Unity, BepInEx or Harmony types in this file: the unit tests link it.
    //
    // Wire numbers. Append only; never reuse or renumber. h->c = host to guest, c->h = guest to
    // host. Who may send what is decided in MsgPolicy, not here.
    public enum MsgType : byte
    {
        InputState     = 0x01,
        RoomTransition = 0x02,
        BiomeOrder     = 0x04,
        LayoutData     = 0x05,
        SpawnData      = 0x06,
        TerrainData    = 0x07,
        PlayerState    = 0x08,
        PvpMode        = 0x09,
        PvpSkillDrop   = 0x0A,
        PvpReset       = 0x0B,
        SkillPickup    = 0x0C,
        PlayerConfig   = 0x0D,
        PvpChoice      = 0x0E,
        Ping           = 0x0F,
        Pong           = 0x10,
        EnemyState     = 0x11,
        EnemyDied      = 0x12,
        EnemySpawn     = 0x13,
        SurvivalCleared = 0x14,
        Hello          = 0x15,
        Welcome        = 0x16, // h->c: [u16 assignedSlot]
        Reject         = 0x17, // h->c: [byte reason] and what belongs to it, see Handshake.cs - then close
        LootEvent      = 0x18, // BOTH ways: relayed pickup/economy RESULT -
                               // [byte kind][byte slot]... see PickupSyncPatch codec
#if DEBUG
        DriveGo        = 0x19, // h->c, test builds only (AutoTest): rendezvous
                               // complete - every instance opens its scripted drive NOW.
                               // Empty payload; deterministic synchronized drive windows.
#endif
        Leave          = 0x1A, // c->h: DELIBERATE exit goodbye - sent
                               // immediately before a planned link teardown (app quit /
                               // scenario finish). Lets the host log an orderly INFO goodbye
                               // instead of a disconnect warning. Empty payload.
        EntitySpawn    = 0x1B, // h->c: summoner minion spawned (see EntitySpawnSync)
        TutorialEvent  = 0x1C, // both ways: tutorial skill choice / adventure request / start / wait for the cutscene
        PauseState     = 0x1D, // both ways: who has the pause menu open; is the world paused
        DumpRequest    = 0x1E, // both ways: every instance writes its recent sync recording
        ChestKind      = 0x1F, // h->c: which kind of chest stands at a position
        // 0x20 and 0x21 were reserved and never sent.
        HostSettings   = 0x22, // h->c: the host's synced settings
        KeepAlive      = 0x23, // both ways, UDP only, empty: see UdpTransport.SendKeepAlives
        StoreStock     = 0x24, // h->c: what is on a shop's shelf, see StoreStockSync
        WizardHit      = 0x2B, // h->c: a hit a wizard took, see WizardHitSync
        TrapClock      = 0x2C, // h->c: which floor traps are active, see TrapClockSync
        BossDuel       = 0x25, // h->c: the boss room: boss alive, then the duel: fight / over / exit open
        PingEmote      = 0x26, // both ways: a "look here" mark or an expression
        FallenState    = 0x27, // h->c: ghosts, souls and whether the run is over, see FallenState.cs
        LevelSummary   = 0x2D, // h->c: the level summary opened on the host, see LevelSummarySync
        ExitPortal     = 0x2E, // h->c: the wizards leave through an exit portal, see ExitPortalSync
        LobbyState     = 0x28, // both ways: who is in, latency, ready; see LobbyWire.cs
        HostLeft       = 0x29, // h->c: the host ends the session on purpose. Empty payload.
        RunStateTaken  = 0x30, // c->h: [u16 floor] the guest has taken over the run, see RunStateWire.cs
        PlayerNotice   = 0x31, // h->c: a player left, is back or is no longer waited for, see PlayerNoticeWire.cs
        ArriveTogether = 0x33, // both ways: everybody enters a new level at once, see ArrivalGate.cs
        FloorLoot      = 0x2F, // h->c: loot appears on the floor or is gone; c->h: drop this, see FloorLootWire
        CardShuffle    = 0x34, // both ways: a game at the card shuffler, see CardShuffleWire
        PlatinumBalance = 0x35, // both ways: how much platinum a player owns, see PurchaseWire
        CursedRelic    = 0x36, // both ways: who may buy the hub's cursed relic, see PurchaseWire
        EvadePush      = 0x37, // h->c: an attack was evaded, or pushed a wizard, see EvadePushWire
        RelicSpent     = 0x32, // c->h: [str relic] the guest used one up at a merchant on their own screen
        SurvivalPull   = 0x39, // h->c: a room that locked pulls this wizard to a place, see RoomPull
        PropBroken     = 0x38, // both ways: a crate, pot, chest or the like is broken, see PropBrokenWire
        HazardRooms    = 0x3A, // h->c: which groups of traps are switched on, see HazardRoomWire
        GrassCut       = 0x3B, // both ways: tall grass that is cut, see GrassCutWire
        AttackTouch    = 0x3C, // h->c: an attack of the last boss or an arrow of the air boss has touched a wizard; or an enemy's attack anything at all, see AttackTouchWire
        TargetCaught   = 0x3D, // h->c: a wizard's arcana has caught or met somebody, and what it does next hangs on that, see TargetCaughtWire
        MinionLasers   = 0x3E, // h->c: the big minion of the chaos signature has fired its lasers, see MinionLasersWire
        WardShot       = 0x3F, // h->c: a wizard's Chaos Ward has thrown its cluster, see WardShotWire
        HubChoice      = 0x40, // both ways: somebody changes the run for the party, see RunChoiceWire
        RunNumbers     = 0x41, // h->c: clocks, enemies defeated, floor times, potions and the map, see RunNumbersWire
        BossLamps      = 0x42, // h->c: the last boss's room has its lamps, see LampsWire
        RunDeeds       = 0x45, // c->h: whom of the run's merchants the guest has dealt with, see RunDeeds
        SwordTouch     = 0x43, // h->c: what a flying sword of UseChaosSwordSummon stuck to, see SwordTouchWire
        ShotTarget     = 0x47, // h->c: whom a phantom knight or a homing missile goes for, see ShotTargetWire
        BroomRoam      = 0x48, // h->c: a broom of the hub sets off, see BroomRoamWire
        DeathCheated   = 0x49, // h->c: a relic kept a wizard alive, and which, see SlotNewsWire
        PlatFound      = 0x4D, // h->c: the relic that finds platinum on the map has found one for a wizard, see SlotNewsWire
        Rebound        = 0x4B, // h->c: where a boomerang turned, or whom a shot touched that goes on to the next, see ReboundWire
        EnemyStatus    = 0x4C, // h->c: an enemy burns, is slowed and so on, see EnemyStatusWire
        VortexCatch    = 0x4A, // h->c: the air boss's vortex caught a wizard, see VortexCatchWire
        ShotPlace      = 0x51, // h->c: where a stuck chaos sword goes off, an orb of the ice boss is aimed and bursts, an enemy aims at the ground, a thunder lancer's stream follows, a thunder seeker leaps, see ShotPlaceWire
        Drill          = 0x52, // h->c: where a drill of earth touched something, and where it was over, see DrillWire
        SignatureBonus = 0x50, // h->c: what a relic of a wizard that counts its casts has collected, see SignatureBonus.cs
        FallPlace      = 0x44, // h->c: [byte slot][f32 x][f32 y] where this wizard comes back after a fall, see PitReturn
        OutfitRefused  = 0x53, // h->c: work on its own outfit that the host does not believe, see OutfitRefused
        StunRecover    = 0x54, // h->c: an enemy is over its stun and shows it, or its ice breaks, see StunRecoverWire
        KnockWall      = 0x55, // h->c: a flying wall of the earth boss was struck, met somebody or bursts, see KnockWallWire
        StruckThings   = 0x56, // h->c: blows on elemental chests and candles, see StruckWire
        ShotMet        = 0x57, // h->c: a shot met another one, a blade or a shield, or a shield broke, see ShotMetWire
        DecoyFell      = 0x58, // h->c: a blow has broken a likeness of ice, see DecoyFellWire
        Music          = 0x59, // h->c: what the host's game was asked to play, and in which scene, see MusicWire
        TrapSprung     = 0x5A, // h->c: somebody stepped on a trap, see TrapSprungWire
        ArcanaRest     = 0x5B, // h->c, to who has just taken over the run, and to all after a long frame of the host: how long the arcana of a wizard have to rest yet, see ArcanaRestWire.cs
        HitCount       = 0x5C, // h->c: how many blows in a row have hit a stunned boss, see HitCountWire
        RunRecord      = 0x5D, // h->c: what the epilogue shows of the run, see RunRecordWire
        KeeperUse      = 0x5E, // both ways: who uses the wardrobe, the spell book, the jukebox, the mirror and others that move for it, see KeeperUse.cs
        AimRead        = 0x5F, // h->c: the way an arcana took when it asked for the aim again, see AimReadWire
        Greeters       = 0x60, // both ways: who of the hub has come out, see Greeters.cs
        StandingThings = 0x61, // h->c, to who has just taken over the run: what stands around somebody or on the floor for a while yet, see StandingThingsWire.cs
        PictureSide    = 0x4E, // h->c: to which side an enemy's picture looks, see PictureSides.cs
        HitNumbers     = 0x46, // h->c: the numbers over those who were hit, see HitNumbersWire
        DragonFlight   = 0x62, // h->c: where the dragons of Aqua Dragon and Dragon Grade fly, see DragonFlight.cs
        WaveWay        = 0x65, // h->c: where a piece of a wave that steers came up, see WaveWayWire
        GhostEmote     = 0x64, // both ways: which emote the ghost of a fallen wizard shows, see GhostEmoteWire
        RelicCount     = 0x66, // h->c: what a relic of a wizard has collected, see RelicCount.cs
        HealthReturn   = 0x6B, // h->c: a wizard whose health comes back by itself glows, sounds and stops, see HealthReturnWire
        LastBlows      = 0x67, // h->c, to who has just joined, and to all a moment after a blow: the last one that stunned each wizard, see LastBlows.cs
        LetOff         = 0x68, // h->c: where an enemy stood as it let something off that moved it, see StrikeHold.cs
        DeadBody       = 0x6A, // h->c: where the body of an enemy that has just died is, see DeadBodyWire
        OwnTouch       = 0x6C, // g->h: the own wizard's arcana has met somebody and is over with that, see OwnTouchWire
        CastRest       = 0x6D, // h->c: whether a relic that rests between casts went off with this one, see CastRest.cs
        RingWay        = 0x6E, // h->c: for which way the Chaos Weapons around a wizard stand, see RingWords.cs
        SecondPress    = 0x69, // both ways: a second press set the own wizard's arcana off, see SecondPress.cs
        WardHealth     = 0x63, // h->c: what a blow has left of a ward's health, see WardHealthWire
    }

    // How a message should be delivered. TCP ignores this (its stream is always
    // reliable+ordered); UDP maps it to a LiteNetLib DeliveryMethod + channel.
    public enum DeliveryMode
    {
        ReliableOrdered, // spawns/deaths/room+pvp events/config - must arrive, in order
        Unreliable       // input + pos/HP/enemy snapshots + ping - latest-wins, stale drops are fine
    }

    internal static class MsgDelivery
    {
        // Per-message delivery policy. TCP ignores it; UDP maps it to a LiteNetLib
        // channel. High-rate state is latest-wins (unreliable); everything the game
        // logic must not lose (spawns, deaths, room/pvp events, config)
        // is reliable-ordered. Input repeats its presses until they are confirmed (InputStreams), so
        // that a lost packet holds up neither it nor the events. Hits and their numbers are repeated too (RepeatedNews). Ping/Pong stay unreliable so retransmits don't skew RTT.
        internal static DeliveryMode DeliveryFor(MsgType type)
        {
            switch (type)
            {
                case MsgType.InputState:
                case MsgType.PlayerState:
                case MsgType.EnemyState:
                case MsgType.FallenState:
                case MsgType.WizardHit:
                case MsgType.HitNumbers:
                case MsgType.DragonFlight:
                case MsgType.WaveWay:
                case MsgType.Ping:
                case MsgType.Pong:
                    return DeliveryMode.Unreliable;
                default:
                    return DeliveryMode.ReliableOrdered;
            }
        }
    }
}
