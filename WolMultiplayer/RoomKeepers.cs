using System;
using System.Collections.Generic;
using Chaos.AnimatorExtensions;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The loadout stand, the wardrobe (Ward), the spell book (Tomi) and the relic chest (Mimi) of the own room move for whoever uses them:
    // they greet, the wardrobe opens its doors and closes them, the book lies open. Each player uses them on the own screen only, so a friend
    // beside them saw a closed wardrobe and heard nothing (menus-room 2026-12-28_03-04-48). At one computer everybody sees and hears it.
    // So each screen tells what its player uses, and the others let their copy move alike. It stays open until nobody uses it, as in the game,
    // which looks at the menus of all its players for that. The menus themselves are only on the screen of whoever uses them.
    // What they do by themselves is IdlePoses'.
    // The same for the mirror, which moves its mouth, the jukebox, which dances to another album, and the bosses at the ending, who strike a
    // pose. Which album is played and shown stays each player's own. Whom people look at, and the face in the mirror: NpcCompany.
    [ModFeature]
    internal static class RoomKeepers
    {
        private const float LookAgainSec = 1f, OwnSec = 1f;
        private const float NoteSec = 0.35f; // JukeboxNpc.waitForNote

        private static readonly Type?[] Kinds =
        {
            null, typeof(LoadoutNpc), typeof(WardrobeNpc), typeof(SpellBookNpc), typeof(MimicNpc), typeof(MirrorNpc), typeof(JukeboxNpc),
            typeof(BossNpc), typeof(BossNpc), typeof(BossNpc), typeof(BossNpc), typeof(BossNpc), typeof(BossNpc), typeof(BossNpc),
        };

        // The bosses are of one class: by the name of their dialogue, "FireBoss-Ending".
        private static readonly string?[] Dialogues = Array.ConvertAll((Keeper[])Enum.GetValues(typeof(Keeper)), k => k >= Keeper.FireBoss ? k + "-Ending" : null);

        // As long as somebody speaks to them (MirrorNpc.Interacted, BossNpc.HandleConditionalInteraction).
        private static readonly string?[] Pose =
        {
            null, null, null, null, null, "Speak", null, "PointDown", "FlexDown", "Laugh", "IdleArmsCrossed", "TauntEnd", "FistPump", "CrossArms",
        };

        private static readonly AccessTools.FieldRef<Npc, Animator> Body = AccessTools.FieldRefAccess<Npc, Animator>("anim");
        private static readonly AccessTools.FieldRef<Npc, bool> Speaks = AccessTools.FieldRefAccess<Npc, bool>("isSpeaking");
        // The game's own notes of what it has shown.
        private static readonly AccessTools.FieldRef<WardrobeNpc, bool> WardrobeShut = AccessTools.FieldRefAccess<WardrobeNpc, bool>("closeAnimPlayed");
        private static readonly AccessTools.FieldRef<SpellBookNpc, bool> BookBack = AccessTools.FieldRefAccess<SpellBookNpc, bool>("returnAnimPlayed");
        private static readonly AccessTools.FieldRef<SpellBookNpc, bool> BookAtPage = AccessTools.FieldRefAccess<SpellBookNpc, bool>("openAnimPlayed");
        private static readonly AccessTools.FieldRef<JukeboxNpc, bool> TrackChanged = AccessTools.FieldRefAccess<JukeboxNpc, bool>("trackChanged");
        private static readonly AccessTools.FieldRef<JukeboxNpc, Vector2> NotesAt = AccessTools.FieldRefAccess<JukeboxNpc, Vector2>("fxPosition");
        private static readonly System.Reflection.MethodInfo EmitNote = AccessTools.Method(typeof(JukeboxNpc), "EmitNote");
        private static readonly AccessTools.FieldRef<MimicNpc, bool> ChestShut = AccessTools.FieldRefAccess<MimicNpc, bool>("closed");

        private static readonly KeeperUse[] _uses = new KeeperUse[NetManager.MaxSlots]; // the own one as it was told
        private static readonly Npc?[] _here = new Npc?[Kinds.Length];
        private static readonly float[] _nextLook = new float[Kinds.Length], _ownUntil = new float[Kinds.Length];
        private static readonly bool[] _greeted = new bool[Kinds.Length]; // since it opened: the greeting shows it closed
        private static readonly GreetingFirst[] _greeting = new GreetingFirst[Kinds.Length]; // for a friend
        private static readonly bool[] _opensNext = new bool[Kinds.Length];                  // once that was seen
        private static Npc? _spokenTo;  // by the own wizard
        private static Npc? _exiting;   // the talk with it ends just now, and its menu opens
        private static bool _ownOnly;
        private static bool _lent;      // the chest: a friend speaks to it
        private static readonly bool[] _posed = new bool[Kinds.Length]; // for a friend
        private static JukeboxNpc? _ownDance; // to the album that the own player chose
        private static bool _dances;    // the jukebox, for a friend
        private static float _nextNote;

        private static void Init(BepInEx.Configuration.ConfigFile cfg)
        {
            NetManager.Handle(MsgType.KeeperUse, (from, data) => Hear(KeeperUse.Read(data, NetManager.MaxSlots, out int slot), slot));
            Pump.Add(116, "room keepers", () => Tick());
        }

        private static IEnumerable<Action> PatchParts(Harmony h)
        {
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(RoomKeepers), name);
            yield return () =>
            {
                foreach (var kind in new[] { typeof(LoadoutNpc), typeof(WardrobeNpc), typeof(SpellBookNpc) })
                    h.Patch(AccessTools.DeclaredMethod(kind, "Interacted"), prefix: Own(nameof(SpokenTo)));
                h.Patch(AccessTools.DeclaredMethod(typeof(MimicNpc), "InteractEvent"), prefix: Own(nameof(ChestSpokenTo)));
                h.Patch(AccessTools.DeclaredMethod(typeof(JukeboxNpc), "Interacted"), prefix: Own(nameof(JukeboxSpokenTo)));
            };
            yield return () =>
            {
                h.Patch(AccessTools.DeclaredMethod(typeof(JukeboxNpc), "SelectAlbum"), postfix: Own(nameof(AlbumChosen)));
                h.Patch(AccessTools.DeclaredMethod(typeof(MirrorNpc), "Interacted"), prefix: Own(nameof(PoserSpokenTo)));
                h.Patch(AccessTools.DeclaredMethod(typeof(BossNpc), "HandleConditionalInteraction"), prefix: Own(nameof(PoserSpokenTo)));
                foreach (var kind in new[] { typeof(MirrorNpc), typeof(BossNpc) })
                    h.Patch(AccessTools.DeclaredMethod(kind, "Exiting"), postfix: Own(nameof(PoserLeft)));
            };
            yield return () =>
            {
                foreach (var kind in new[] { typeof(WardrobeNpc), typeof(SpellBookNpc) })
                    h.Patch(AccessTools.DeclaredMethod(kind, "Exiting"), prefix: Own(nameof(ExitingPrefix)), finalizer: Own(nameof(ExitingFinalizer)));
                h.Patch(AccessTools.PropertyGetter(typeof(PlayerRoomUI), "WardrobeIsOpen"), postfix: Own(nameof(WardrobeIsOpen)));
                h.Patch(AccessTools.PropertyGetter(typeof(PlayerRoomUI), "SpellBookIsOpen"), postfix: Own(nameof(BookIsOpen)));
                h.Patch(AccessTools.PropertyGetter(typeof(PlayerRoomUI), "SpellBookElementChosen"), postfix: Own(nameof(BookIsAtPage)));
            };
        }

        private static void OnSceneLoaded(string scene)
        {
            Array.Clear(_nextLook, 0, _nextLook.Length);
            Array.Clear(_posed, 0, _posed.Length); // the new ones have not moved yet
            Array.Clear(_greeting, 0, _greeting.Length);
            Array.Clear(_opensNext, 0, _opensNext.Length);
            _dances = false;
            if (_spokenTo == null) _spokenTo = null; // Unity's null: gone with the hub, and it must not stay in memory
            if (_ownDance == null) _ownDance = null;
            for (int kind = 0; kind < _here.Length; kind++) if (_here[kind] == null) _here[kind] = null;
        }

        private static void OnSessionEnd()
        {
            Array.Clear(_uses, 0, _uses.Length);
            Array.Clear(_greeted, 0, _greeted.Length);
            Array.Clear(_opensNext, 0, _opensNext.Length);
            StrikePoses(); // nobody is left to hold them for
            Dance();
        }

        private static void OnPeerJoined(int slot)
        {
            for (int other = 0; other < _uses.Length; other++)
                if (other != slot && _uses[other].Keeper != Keeper.None)
                    NetManager.SendToSlot(slot, MsgType.KeeperUse, new KeeperUse { Keeper = _uses[other].Keeper, Stage = _uses[other].Stage }.Write(other));
        }

        private static void OnPeerLeft(int slot)
        {
            if (_uses[slot].Keeper == Keeper.None) return;
            _uses[slot] = default(KeeperUse);
            NetManager.SendMsg(MsgType.KeeperUse, _uses[slot].Write(slot));
        }

        // ---- the own player ----

        // As the game asks: with the talk known already, or another menu open, the menu opens at once.
        private static void SpokenTo(Npc __instance, bool ___isSpeaking, bool ___dialogCompleted)
        {
            if (NetManager.SessionActive && !___isSpeaking && !___dialogCompleted && !PlayerRoomUI.CurrentUI.AnyUIOpen) Greets(__instance);
        }

        private static void ChestSpokenTo(MimicNpc __instance, ref bool ___isSpeaking)
        {
            GiveBack(__instance);
            if (!NetManager.SessionActive || ___isSpeaking) return;
            // An open one jumps, but not while it still does something else. Then it is only spoken to.
            if (ChestShut(__instance) || AnimationExtension.AnimPlayed(Body(__instance), 1f)) Greets(__instance);
            else _spokenTo = __instance;
        }

        private static void JukeboxSpokenTo(Npc __instance, bool ___isSpeaking)
        {
            if (___isSpeaking) return;
            _ownDance = null; // the last one, if its music still fades in
            if (NetManager.SessionActive) Greets(__instance);
        }

        private static void AlbumChosen(JukeboxNpc __instance) => _ownDance = __instance;

        private static void PoserSpokenTo(Npc __instance) => _spokenTo = __instance;

        private static void PoserLeft(Npc __instance)
        {
            if (_spokenTo == __instance) _spokenTo = null;
        }

        private static void Greets(Npc keeper)
        {
            _spokenTo = keeper;
            var use = new KeeperUse { Keeper = KindOf(keeper), Stage = KeeperStage.Talk, Greets = true };
            _greeted[(int)use.Keeper] = true;
            Tell(use);
        }

        private static void Tell(KeeperUse use)
        {
            int own = InputCapture.LocalSlot;
            NetManager.SendMsg(MsgType.KeeperUse, use.Write(own));
            use.Greets = false;
            _uses[own] = use;
        }

        private static KeeperUse OwnUse()
        {
            var use = new KeeperUse();
            if (PlayerRoomUI.CurrentUIExists)
            {
                var menus = PlayerRoomUI.CurrentUI;
                _ownOnly = true;
                try
                {
                    if (menus.WardrobeIsOpen) use = new KeeperUse { Keeper = Keeper.Wardrobe, Stage = KeeperStage.Open };
                    else if (menus.SpellBookIsOpen) use = new KeeperUse { Keeper = Keeper.Book, Stage = menus.SpellBookElementChosen ? KeeperStage.Page : KeeperStage.Open };
                }
                finally { _ownOnly = false; }
            }
            if (use.Keeper != Keeper.None) return use;
            var spokenTo = _spokenTo != null && Speaks(_spokenTo) && !_lent ? KindOf(_spokenTo) : Keeper.None;
            // It dances until the player walks away and the new album plays (JukeboxNpc.HandleTransition).
            if (_ownDance != null && !TrackChanged(_ownDance) && !SoundManager.BGMTransitionInProgress) _ownDance = null;
            if (_ownDance != null && (spokenTo == Keeper.None || spokenTo == Keeper.Jukebox)) use = new KeeperUse { Keeper = Keeper.Jukebox, Stage = KeeperStage.Open };
            else if (spokenTo != Keeper.None) use = new KeeperUse { Keeper = spokenTo, Stage = KeeperStage.Talk };
            return use;
        }

        private static void Tick()
        {
            if (!NetManager.SessionActive) return;
            var own = OwnUse();
            if (own.Keeper != Keeper.None) _ownUntil[(int)own.Keeper] = Time.unscaledTime + OwnSec;
            if (!own.SameAs(_uses[InputCapture.LocalSlot])) Tell(own);
            for (int kind = 0; kind < _opensNext.Length; kind++)
                if (_opensNext[kind]) OpensAfterGreeting((Keeper)kind);
            // Somebody opened it before this screen had it.
            if (!_opensNext[(int)Keeper.Wardrobe] && FriendsHaveOpen(Keeper.Wardrobe) && Here(Keeper.Wardrobe) is WardrobeNpc wardrobe && WardrobeShut(wardrobe)) Opens(wardrobe);
            if (!_opensNext[(int)Keeper.Book] && FriendsHaveOpen(Keeper.Book) && Here(Keeper.Book) is SpellBookNpc book && BookBack(book)) Opens(book);
            StrikePoses();
            Dance();
        }

        // ---- the others ----

        // The slot of a guest's message has already been replaced with that guest's own.
        private static void Hear(KeeperUse use, int slot)
        {
            var before = _uses[slot];
            _uses[slot] = new KeeperUse { Keeper = use.Keeper, Stage = use.Stage };
            var keeper = use.Keeper != Keeper.None ? Here(use.Keeper) : null;
            if (keeper == null) return;
            if (use.Greets) Greet(keeper, use.Keeper);
            else if (use.IsOpen(use.Keeper) && !before.IsOpen(use.Keeper) && (keeper is JukeboxNpc || !LooksOpen(keeper))) OpensAfterGreeting(use.Keeper);
        }

        // The host's wardrobe greeted for one frame and opened, and a guest heard of both at once: no greeting and no creak there (menus-versus
        // 2026-12-28_11-50-36, 92.6 s).
        private static void OpensAfterGreeting(Keeper kind)
        {
            int i = (int)kind;
            var keeper = Here(kind);
            _opensNext[i] = keeper != null && FriendsHaveOpen(kind) && _greeting[i].IsDue(Time.frameCount, Stands(keeper, GreetingOf(kind)));
            if (_opensNext[i] || keeper == null || !FriendsHaveOpen(kind)) return;
            if (keeper is JukeboxNpc jukebox) ShowNewAlbum(jukebox);
            else Opens(keeper);
        }

        private static string GreetingOf(Keeper kind) =>
            kind == Keeper.Loadout || kind == Keeper.Jukebox ? "Interact" : kind == Keeper.Wardrobe ? "Bounce" : kind == Keeper.Book ? "BigChomp" : "Jump";

        // As the game does it on the screen of whoever speaks to it.
        private static void Greet(Npc keeper, Keeper kind)
        {
            _greeted[(int)kind] = true;
            _greeting[(int)kind].Begins(Time.frameCount);
            string pose = GreetingOf(kind);
            if (keeper is MimicNpc chest && ChestShut(chest))
            {
                pose = "Open";
                ChestShut(chest) = false;
            }
            Body(keeper).Play(pose, -1, 0f);
        }

        private static void Opens(Npc keeper)
        {
            _greeted[(int)KindOf(keeper)] = false;
            Body(keeper).Play(keeper is WardrobeNpc ? "Open" : "Straighten", -1, 0f);
            if (keeper is WardrobeNpc wardrobe) WardrobeShut(wardrobe) = false;
            if (keeper is SpellBookNpc book) BookBack(book) = BookAtPage(book) = false; // the game then opens it at a page and puts it back
        }

        // As JukeboxNpc.SelectAlbum, without the music and the picture of the album, which are the friend's own.
        private static void ShowNewAlbum(JukeboxNpc jukebox)
        {
            NotesAt(jukebox) = jukebox.transform.position + Vector3.up;
            jukebox.PlayDefaultEmote();
            Body(jukebox).Play("Dance", -1, 0f);
            FriendSounds.Play("StandardChestSpawn", jukebox.transform);
            for (int i = 0; i < 5; i++)
                PoolManager.GetPoolItem<ParticleEffect>("SparkleAura").Emit(3, NotesAt(jukebox) + new Vector2(UnityEngine.Random.Range(-0.75f, 0.75f), 0.25f),
                    ParticleEffectOverrides.LayerOverlayDoodad, null, 0f, null, null);
        }

        // For a friend. The own dance is the game's; when it ends first, this one goes on.
        private static void Dance()
        {
            bool friends = FriendsHaveOpen(Keeper.Jukebox);
            if (!friends && !_dances) return;
            if (_opensNext[(int)Keeper.Jukebox] || !(Here(Keeper.Jukebox) is JukeboxNpc jukebox)) return;
            _dances = friends;
            if (!friends)
            {
                if (_ownDance == null) Body(jukebox).Play("Idle");
                return;
            }
            if (Stands(jukebox, "Idle")) Body(jukebox).Play("Dance", -1, 0f);
            if (Time.time < _nextNote) return;
            _nextNote = Time.time + NoteSec;
            NotesAt(jukebox) = jukebox.transform.position + Vector3.up;
            EmitNote.Invoke(jukebox, null);
        }

        private static bool Stands(Npc npc, string pose) => Body(npc).GetCurrentAnimatorStateInfo(0).IsName(pose);

        // The mirror and the bosses. While the own player speaks to them the game does it.
        private static void StrikePoses()
        {
            for (int kind = 0; kind < Pose.Length; kind++)
            {
                string? pose = Pose[kind];
                if (pose == null) continue;
                bool friends = FriendsHaveOpen((Keeper)kind, KeeperStage.Talk);
                if (!friends && !_posed[kind]) continue;
                var npc = Here((Keeper)kind);
                if (npc == null) continue;
                _posed[kind] = friends;
                if (npc == _spokenTo && Speaks(npc)) continue;
                if (!friends) Body(npc).Play(npc is MirrorNpc ? "Float" : "Idle");
                else if (!Stands(npc, pose))
                {
                    if (npc is MirrorNpc mirror) NpcCompany.SpeaksAlready(mirror);
                    Body(npc).Play(pose);
                }
            }
        }

        internal static bool FriendsSpeakToMirror => FriendsHaveOpen(Keeper.Mirror, KeeperStage.Talk);

#if DEBUG
        /// <summary>hit-count: both words of a friend in one frame.</summary>
        internal static void HearAtOnce(int slot, Keeper keeper)
        {
            Hear(new KeeperUse { Keeper = keeper, Stage = KeeperStage.Talk, Greets = true }, slot);
            Hear(new KeeperUse { Keeper = keeper, Stage = KeeperStage.Open }, slot);
        }

        internal static void HearFree(int slot) => Hear(default(KeeperUse), slot);

        /// <summary>A friend speaks to this one, and it holds the pose for it.</summary>
        internal static bool PosesForFriend(Npc npc)
        {
            var kind = KindOf(npc);
            return Pose[(int)kind] is string pose && FriendsHaveOpen(kind, KeeperStage.Talk) && Stands(npc, pose);
        }
#endif

        private static bool LooksOpen(Npc keeper) => !_greeted[(int)KindOf(keeper)]
            && !(keeper is WardrobeNpc wardrobe ? WardrobeShut(wardrobe) : keeper is SpellBookNpc book && BookBack(book));

        private static bool FriendsHaveOpen(Keeper keeper, KeeperStage least = KeeperStage.Open)
        {
            if (!NetManager.SessionActive) return false;
            int own = InputCapture.LocalSlot;
            for (int slot = 0; slot < _uses.Length; slot++)
                if (slot != own && _uses[slot].Keeper == keeper && _uses[slot].Stage >= least) return true;
            return false;
        }

        // The game asks these only for how the two look. As the own talk ends it asks whether the thing has to open yet.
        // Without a session the game's own answer stays untouched.
        private static bool AsksForFriends => !_ownOnly && NetManager.SessionActive;

        private static void WardrobeIsOpen(ref bool __result)
        {
            if (AsksForFriends) __result = _exiting != null ? LooksOpen(_exiting) : __result || FriendsHaveOpen(Keeper.Wardrobe);
        }

        private static void BookIsOpen(ref bool __result)
        {
            if (AsksForFriends) __result = _exiting != null ? LooksOpen(_exiting) : __result || FriendsHaveOpen(Keeper.Book);
        }

        private static void BookIsAtPage(ref bool __result)
        {
            if (AsksForFriends) __result = __result || !_opensNext[(int)Keeper.Book] && FriendsHaveOpen(Keeper.Book, KeeperStage.Page);
        }

        private static void ExitingPrefix(Npc __instance)
        {
            if (NetManager.SessionActive) _exiting = __instance;
        }

        private static void ExitingFinalizer(Npc __instance)
        {
            if (_exiting != null) _greeted[(int)KindOf(__instance)] = _opensNext[(int)KindOf(__instance)] = false;
            _exiting = null;
        }

        // ---- the chest never closes in the middle of a talk (IdlePoses) ----

        internal static void Lend(Npc chest)
        {
            if (Speaks(chest)) return;
            _lent = ChestIsUsed(chest);
            if (_lent) Speaks(chest) = true;
        }

        internal static bool ChestIsUsed(Npc chest)
        {
            if (Speaks(chest)) return true;
            int own = InputCapture.LocalSlot;
            for (int slot = 0; slot < _uses.Length; slot++)
                if (slot != own && _uses[slot].Keeper == Keeper.Chest) return true;
            return false;
        }

        internal static void GiveBack(Npc chest)
        {
            if (!_lent) return;
            _lent = false;
            Speaks(chest) = false;
        }

        // ---- which is which ----

        private static Keeper KindOf(Npc keeper) =>
            (Keeper)Math.Max(0, keeper is BossNpc ? Array.IndexOf(Dialogues, keeper.myDialogID) : Array.IndexOf(Kinds, keeper.GetType()));

        /// <summary>It moves for a friend and not for the own wizard: its sounds come from there then (FriendSounds).</summary>
        internal static bool IsFriends(Npc npc)
        {
            var kind = KindOf(npc);
            return kind != Keeper.None && npc.player == null && Time.unscaledTime > _ownUntil[(int)kind];
        }

        private static Npc? Here(Keeper keeper)
        {
            int kind = (int)keeper;
            if (_here[kind] != null) return _here[kind];
            if (Time.unscaledTime < _nextLook[kind]) return null;
            _nextLook[kind] = Time.unscaledTime + LookAgainSec;
            if (Dialogues[kind] == null) return _here[kind] = UnityEngine.Object.FindObjectOfType(Kinds[kind]) as Npc; // slow
            foreach (var boss in UnityEngine.Object.FindObjectsOfType<BossNpc>())
                if (boss.myDialogID == Dialogues[kind]) return _here[kind] = boss;
            return null;
        }
    }
}
