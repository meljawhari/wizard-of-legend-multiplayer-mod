using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // What a blow changes without breaking it: an elemental chest opens when it is hit with its elements in their order, each time by
    // another arcana, and a wrong one starts it over; a candle goes out, and fire lights it again.
    // Each screen counted the blows that its own copies landed. One that landed on the host only left a guest's chest asking for an
    // element that was solved already (rooms-earth-1 2026-12-27_22-31-52, 32.2 s), and one on a guest only could open it there alone, without its loot.
    // So only the host's blows count. It tells every change (MsgType.StruckThings) and the guest lets the game show it.
    // A tree that is hit drops two or three leaves. The drill of a guest's lancer brushed one that the host's, 0.03 units beside it, did not
    // (rooms-earth-2 2026-12-27_22-44-28, 105.6 s). So a guest shows them at once for its own wizard's blows only, and for all others by the host's word.
    // Every other blow that something outlasts goes the same way: its sound and spark come at once for the own wizard's, else by the host's word (Blow).
    // What breaks is PropSync's. The second sound of a critical blow on something that outlasts it goes with these too: a guest hears it by the
    // host's word only (PropSync.HostTellsHowHeavy).
    [ModFeature]
    internal static class StruckSync
    {
        private const float SamePlace = 0.5f;
        private const float SameBody = 1f;    // a barrel slides
        private const float FreshSec = 0.5f;  // what waited longer is shown without effect and sound
        private const float RetrySec = 0.25f; // it is not there yet: a chest waits for the host's answer (ChestSyncPatch)
        private const float GiveUpSec = 10f;
        private const float OwnLeavesSec = 2f; // so long the host's word about a blow of the own wizard may take

        private static readonly AccessTools.FieldRef<TreasureChestElemental, int> Solved =
            AccessTools.FieldRefAccess<TreasureChestElemental, int>("currentReqIndex");
        private static readonly AccessTools.FieldRef<TreasureChestElemental, int> Length =
            AccessTools.FieldRefAccess<TreasureChestElemental, int>("currentMaxIndex");
        private static readonly AccessTools.FieldRef<TreasureChestElemental, SpriteRenderer[]> Icons =
            AccessTools.FieldRefAccess<TreasureChestElemental, SpriteRenderer[]>("eleReqSpriteArray");
        private static readonly AccessTools.FieldRef<Candle, bool> IsOut = AccessTools.FieldRefAccess<Candle, bool>("off");
        private static readonly MethodInfo Advance = AccessTools.Method(typeof(TreasureChestElemental), "AdvanceElementSequence");
        private static readonly MethodInfo StartOver = AccessTools.Method(typeof(TreasureChestElemental), "ResetElementSequence");
        private static readonly MethodInfo BlowOut = AccessTools.Method(typeof(Candle), "BlowOut");
        private static readonly MethodInfo Light = AccessTools.Method(typeof(Candle), "Light");

        private static readonly AccessTools.FieldRef<Tree, bool> NoLeaves = AccessTools.FieldRefAccess<Tree, bool>("skipLeafEmit");
        private static readonly AccessTools.FieldRef<Tree, bool> IsSmall = AccessTools.FieldRefAccess<Tree, bool>("smallTree");
        private static readonly AccessTools.FieldRef<Tree, LeafEmitter.LeafColor> ColorOf = AccessTools.FieldRefAccess<Tree, LeafEmitter.LeafColor>("leafColor");
        // As in Tree.TakeDamageEvent.
        private static readonly Vector3 LeavesFrom = new Vector3(0f, 3.5f, -3.5f), LeavesOfASmallOneFrom = new Vector3(0f, 2.5f, -3.5f);

        private struct Shown
        {
            public Vector2 At;
            public float Until; // unscaled time
        }

        private sealed class News
        {
            public Struck Thing;
            public bool Earlier;
            public float Received;        // unscaled time
            public float LookedSince = -1f;
        }

        private static readonly List<Struck> _toSend = new List<Struck>(); // host
        private static readonly List<News> _news = new List<News>();       // guest; only the host's NewFloor empties it
        private static readonly List<Shown> _ownLeaves = new List<Shown>(); // guest: shown already, the host's word is still to come
        private static readonly List<Shown> _ownBlows = new List<Shown>();  // likewise
        private static float _nextLook;

        private static bool IsGuest => NetManager.IsConnected && !NetManager.IsHost;
        private static bool Hosting => NetManager.IsHost && NetManager.HostsSession;

        private static void Init(BepInEx.Configuration.ConfigFile cfg)
        {
            NetManager.Handle(MsgType.StruckThings, (from, data) => GuestReceive(StruckWire.Read(data)));
            WorldReplay.Served += (connId, slot) => SendAllTo(slot);
            // Before the broken props (657): the last blow on a chest also opens it, and the elements have to go first.
            Pump.Add(656, "struck things", () => Tick());
        }

        private static void Patch(Harmony h)
        {
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(StruckSync), name);
            h.Patch(AccessTools.Method(typeof(TreasureChestElemental), "OnDamageTaken"), prefix: Own(nameof(BlowCounts)));
            h.Patch(Advance, postfix: Own(nameof(HasAdvanced)));
            h.Patch(StartOver, postfix: Own(nameof(HasStartedOver)));
            h.Patch(AccessTools.Method(typeof(Candle), "TakeDamageEventHandler"),
                prefix: Own(nameof(CandlePrefix)), postfix: Own(nameof(CandlePostfix)));
            h.Patch(AccessTools.Method(typeof(Tree), "TakeDamageEvent"), prefix: Own(nameof(LeavesFall)));
        }

        private static void OnSceneLoaded(string scene)
        {
            // A scene loaded on top of the current one leaves the floor as it is.
            if (SceneManager.GetActiveScene().name == scene) NewFloor();
        }

        // The rooms are thrown away and built anew: a guest looked for what broke in the first ones (chest-sync 2026-12-30_20-19-09).
        private static void OnLayoutAgain() => NewFloor();

        private static void NewFloor()
        {
            _toSend.Clear();
            _ownLeaves.Clear();
            _ownBlows.Clear();
#if DEBUG
            StatChanges = 0;
#endif
            if (Hosting) NetManager.SendMsg(MsgType.StruckThings, StruckWire.Write(new StruckMessage { NewFloor = true }));
        }

        private static void OnSessionEnd()
        {
            _toSend.Clear();
            _news.Clear();
            _ownLeaves.Clear();
            _ownBlows.Clear();
            _props.Changed();
        }

        // ---- the game's blows ----

        private static bool BlowCounts() => !IsGuest;

        private static void HasAdvanced(TreasureChestElemental __instance)
        {
            if (Hosting) Tell(Describe(__instance));
        }

        private static void HasStartedOver(TreasureChestElemental __instance, bool __0)
        {
            if (Hosting && !__0) Tell(Describe(__instance)); // __0: it only appears
        }

        private static bool CandlePrefix(Candle __instance, out bool __state)
        {
            __state = IsOut(__instance);
            return !IsGuest;
        }

        private static void CandlePostfix(Candle __instance, bool __state)
        {
            if (Hosting && IsOut(__instance) != __state) Tell(Describe(__instance));
        }

        private static bool LeavesFall(Tree __instance, AttackInfo __0, Entity __1)
        {
            if (NoLeaves(__instance)) return true; // the game shows none then
            var wizard = (__1 != null ? __1 : __0 != null ? __0.entity : null) as Player;
            if (Hosting) _toSend.Add(At(__instance, StruckKind.Leaves, StruckWire.Leaves((int)ColorOf(__instance), IsSmall(__instance), wizard != null ? wizard.playerID : -1)));
            if (!IsGuest) return true;
            if (wizard == null || wizard.playerID != NetManager.OwnSlot) return false;
            Remember(_ownLeaves, __instance.transform.position);
            return true;
        }

        private static void ShowLeaves(Struck news)
        {
            StruckWire.ReadLeaves(news.State, out int color, out bool small, out int slot);
            var at = new Vector2(news.X, news.Y);
            if (slot == NetManager.OwnSlot && WasShown(_ownLeaves, at, SamePlace)) return;
            PoolManager.GetPoolItem<LeafEmitter>("FallingLeafEmitter").EmitSingle(UnityEngine.Random.Range(2, 4),
                (Vector3)at + (small ? LeavesOfASmallOneFrom : LeavesFrom), null, null, 0f, null, (LeafEmitter.LeafColor)color);
        }

        private static void Remember(List<Shown> shown, Vector2 at)
        {
            float now = Time.unscaledTime;
            shown.RemoveAll(own => now > own.Until);
            shown.Add(new Shown { At = at, Until = now + OwnLeavesSec });
        }

        // Each counts for one word.
        private static bool WasShown(List<Shown> shown, Vector2 at, float within)
        {
            float now = Time.unscaledTime;
            shown.RemoveAll(own => now > own.Until);
            int which = shown.FindIndex(own => Vector2.Distance(own.At, at) < within);
            if (which >= 0) shown.RemoveAt(which);
            return which >= 0;
        }

        /// <summary>Guest: a blow of the own wizard is being shown at a prop there.</summary>
        internal static void OwnBlow(Vector2 at) => Remember(_ownBlows, at);

        /// <summary>Host: a blow was shown at a prop, and the prop still stands. wizard: whose it was, null = no wizard's.</summary>
        internal static void TellBlow(Health thing, HitLook look, Player? wizard)
        {
            if (!Hosting) return;
            look.Critical = false; // TellHeavy says that, to the one whose blow it was too
            Vector2 at = HitLooks.PlaceOf(thing);
            _toSend.Add(new Struck
            {
                Kind = StruckKind.Blow, Look = look.Bits, X = at.x, Y = at.y,
                State = StruckWire.Blow(thing.flashRedOnHit && !look.Guarded && !look.Shielded, wizard != null ? wizard.playerID : -1)
            });
        }

        // One look a picture, however many blows it brings.
        private static readonly SharedSearch<Destructible> _props = new SharedSearch<Destructible>(() => UnityEngine.Object.FindObjectsOfType<Destructible>());

        private static void ShowBlow(Struck news)
        {
            StruckWire.ReadBlow(news.State, out bool flashes, out int slot);
            var at = new Vector2(news.X, news.Y);
            if (slot == NetManager.OwnSlot && WasShown(_ownBlows, at, SameBody)) return;
            HitLooks.Show(at, HitLook.Of(news.Look));
            if (!flashes) return;
            Health? nearest = null;
            float least = SameBody;
            foreach (var prop in _props.LookNow())
            {
                if (prop == null || prop.destroyed || prop.health == null) continue;
                float distance = Vector2.Distance(HitLooks.PlaceOf(prop.health), at);
                if (distance >= least) continue;
                least = distance;
                nearest = prop.health;
            }
            if (nearest != null) HitLooks.Flash(nearest);
        }

        private static void Tell(Struck change)
        {
            _toSend.Add(change);
#if DEBUG
            StatChanges++;
#endif
        }

        /// <summary>Host: a critical blow was heard here, and what it hit still stands.</summary>
        internal static void TellHeavy(Health thing)
        {
            if (!Hosting) return;
            Vector2 at = HitLooks.PlaceOf(thing); // where the game plays it, not at the thing's foot
            _toSend.Add(new Struck { Kind = StruckKind.Heavy, X = at.x, Y = at.y });
#if DEBUG
            Diagnostics.SoundRecorder.HeavyBlow(at);
#endif
        }

        private static Struck Describe(TreasureChestElemental chest) => At(chest, StruckKind.Chest, (byte)Solved(chest));
        private static Struck Describe(Candle candle) => At(candle, StruckKind.Candle, (byte)(IsOut(candle) ? 1 : 0));

        private static Struck At(Component thing, StruckKind kind, byte state)
        {
            Vector2 at = thing.transform.position;
            return new Struck { Kind = kind, State = state, X = at.x, Y = at.y };
        }

        private static void Tick()
        {
            if (!Hosting && !IsGuest) return;
            _props.Changed();
            if (Hosting)
            {
                if (_toSend.Count == 0) return;
                Send(_toSend, false, false, message => NetManager.SendMsg(MsgType.StruckThings, message));
                ThrottledLog.Info("struck", $"[Struck] {_toSend.Count} changes told, the last: {_toSend[_toSend.Count - 1].Kind} {_toSend[_toSend.Count - 1].State}.");
                _toSend.Clear();
            }
            else if (_news.Count > 0 && Time.unscaledTime >= _nextLook && IsGuest && FloorLootSync.GuestFloorReady) ShowNews();
        }

        // ---- host ----

        private static void Send(List<Struck> things, bool newFloor, bool earlier, Action<byte[]> send)
        {
            for (int first = 0; first < things.Count || newFloor; first += StruckWire.MaxThings)
            {
                var message = new StruckMessage { NewFloor = newFloor, Earlier = earlier };
                message.Things.AddRange(things.GetRange(first, Math.Min(StruckWire.MaxThings, things.Count - first)));
                send(StruckWire.Write(message));
                newFloor = false;
            }
        }

        // The things themselves know it, so what was struck before anybody joined counts too.
        private static void SendAllTo(int slot)
        {
            var all = new List<Struck>();
            foreach (var chest in SceneLook.All<TreasureChestElemental>())
                if (Solved(chest) > 0) all.Add(Describe(chest));
            foreach (var candle in SceneLook.All<Candle>())
                if (IsOut(candle)) all.Add(Describe(candle));
            Send(all, true, true, message => NetManager.SendToSlot(slot, MsgType.StruckThings, message));
        }

        // ---- guest ----

        private static void GuestReceive(StruckMessage message)
        {
            if (message.NewFloor) _news.Clear();
            foreach (var thing in message.Things)
            {
                if (thing.Kind != StruckKind.Leaves && thing.Kind != StruckKind.Blow) _news.Add(new News { Thing = thing, Earlier = message.Earlier, Received = Time.unscaledTime });
                else if (!FloorLootSync.GuestFloorReady) continue;
                else if (thing.Kind == StruckKind.Blow) ShowBlow(thing);
                else ShowLeaves(thing); // needs no tree: the blow may have felled it
            }
            _nextLook = 0f;
        }

        private static void ShowNews()
        {
            float now = Time.unscaledTime;
            _nextLook = now + RetrySec;
            var chests = UnityEngine.Object.FindObjectsOfType<TreasureChestElemental>(); // slow
            var candles = UnityEngine.Object.FindObjectsOfType<Candle>();
            for (int i = 0; i < _news.Count; i++)
            {
                var news = _news[i];
                if (news.LookedSince < 0f) news.LookedSince = now;
                bool quiet = news.Earlier || now - news.Received > FreshSec;
                if (!Show(news.Thing, chests, candles, quiet))
                {
                    if (now - news.LookedSince < GiveUpSec) continue;
                    ThrottledLog.Warn("struck-missing", $"[Struck] No {news.Thing.Kind} stands at ({news.Thing.X:F1}, {news.Thing.Y:F1}).");
                }
#if DEBUG
                else if (news.Thing.Kind != StruckKind.Heavy) StatChanges++;
#endif
                _news.RemoveAt(i--);
            }
        }

        // False while it is not there yet.
        private static bool Show(Struck news, TreasureChestElemental[] chests, Candle[] candles, bool quiet)
        {
            if (news.Kind == StruckKind.Heavy)
            {
                if (!quiet) SoundManager.PlayWithDistAndSPR(HitEffects.CriticalSound, new Vector2(news.X, news.Y), 1f);
                return true;
            }
            if (news.Kind == StruckKind.Chest)
            {
                var chest = Nearest(chests, news);
                if (chest == null || Length(chest) < Math.Max((int)news.State, 1)) return false; // its Start sets the length
                if (quiet) PropSync.Quietly(() => Show(chest, news.State, true));
                else Show(chest, news.State, false);
                return true;
            }
            var candle = Nearest(candles, news);
            if (candle == null) return false;
            bool isOut = news.State == 1;
            if (IsOut(candle) == isOut) return true;
            IsOut(candle) = isOut;
            var change = isOut ? BlowOut : Light;
            if (quiet) PropSync.Quietly(() => change.Invoke(candle, null));
            else change.Invoke(candle, null);
            return true;
        }

        private static void Show(TreasureChestElemental chest, int solved, bool quiet)
        {
            if (chest.destroyed) // by PropSync's news: only the elements over it are left
            {
                for (int i = 0; i < solved; i++) Icons(chest)[i].enabled = false;
                Solved(chest) = solved;
                return;
            }
            int steps = StruckWire.Steps(Solved(chest), solved, out bool startsOver);
            if (startsOver) StartOver.Invoke(chest, new object[] { quiet });
            for (int i = 0; i < steps; i++) Advance.Invoke(chest, null); // the last one opens it
        }

        private static T? Nearest<T>(T[] things, Struck news) where T : Component
        {
            T? best = null;
            float nearest = SamePlace;
            foreach (var thing in things)
            {
                if (thing == null) continue;
                float distance = Vector2.Distance(thing.transform.position, new Vector2(news.X, news.Y));
                if (distance >= nearest) continue;
                nearest = distance;
                best = thing;
            }
            return best;
        }

#if DEBUG
        internal static int StatChanges; // on this floor: told by the host, or shown here
        internal static int SolvedOf(TreasureChestElemental chest) => Solved(chest);
        internal static bool Out(Candle candle) => IsOut(candle);
#endif
    }
}
