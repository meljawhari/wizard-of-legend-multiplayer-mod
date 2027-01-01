using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Treasure chests: TreasureChest.Start turns some chests into a party chest, an elemental chest
    // or a mimic, by Unity's random generator, which differs between instances. Only the host rolls.
    // It sends what each chest became (MsgType.ChestKind). A guest hides a chest that could roll
    // until it knows the answer, then lets the game's own Start produce exactly that.
    //
    // Mimics are enemies with ids of the host: one rolled while the floor is generated is created by
    // the guest too and bound by SceneEnemySync; a later one arrives as an EnemySpawn.
    //
    // A chest that is opened as it appears had shown its sparkle on some screens only: that comes from its animation, which
    // the opening ends (air 790.7 s, a wizard already spinning there). Now it shows it as it opens, if it had not yet.
    //
    // A held chest must not have moved before: its animation begins 1.5 units above the floor, in the frame before Start, and takes the
    // place where it finds the picture as it is switched on again for the place of rest. The guest's chest hung in the air for good
    // (rooms-earth-1 2026-12-28_01-13-14_L1, floors 3 and 4). So on a guest it stands still until Start.
    //
    // Both sides log "[Chest] final ..." once per chest, so that two logs can be compared.
    [ModFeature]
    internal static class ChestSyncPatch
    {
        private const float SamePlaceRange = 0.5f;
        private const float AnswerTimeoutSec = 5f; // from when the guest's floor is ready

        private static readonly FieldInfo CompassField = AccessTools.Field(typeof(TreasureChest), "compassTrigger");
        private static readonly FieldInfo OrderField = AccessTools.Field(typeof(TreasureChestElemental), "eleReqArray");
        private static readonly FieldInfo OrderLengthField = AccessTools.Field(typeof(TreasureChestElemental), "currentMaxIndex");
        private static readonly FieldInfo OrderSpritesField = AccessTools.Field(typeof(TreasureChestElemental), "eleReqSpriteArray");
        private static readonly FieldInfo ElementSpritesField = AccessTools.Field(typeof(TreasureChestElemental), "spriteArray");
        // Compared with Random.value, 0 to 1.
        private static readonly FieldInfo PartyChance = AccessTools.Field(typeof(TreasureChest), "partyChance");
        private static readonly FieldInfo ElementalChance = AccessTools.Field(typeof(TreasureChest), "elementalChance");
        private static readonly FieldInfo MimicChance = AccessTools.Field(typeof(TreasureChest), "mimicChance");
        private static readonly MethodInfo ResetOrder = AccessTools.Method(typeof(TreasureChestElemental), "ResetElementSequence");
        private static readonly MethodInfo SetType = AccessTools.Method(typeof(TreasureChest), "SetChestType");
        private static readonly MethodInfo StartMethod = AccessTools.Method(typeof(TreasureChest), "Start");

        // Which of the elemental chest's sprites shows an ElementType (fire, water, air, lightning, earth).
        private static readonly int[] SpriteOfElement = { 0, 4, 1, 3, 2 };

        // A chest rolled while the floor is generated. A failed attempt is destroyed with its rooms
        // and generated again, so nothing is sent before the generation has finished.
        private sealed class Pending
        {
            public ChestInfo Info = null!;
            public Transform? Parent;
            public bool HadParent;
            public Vector3 Local;
        }

        private sealed class HeldChest
        {
            public TreasureChest Chest = null!;
            public float Since = -1f; // -1: the floor is not ready
        }

        // Host: sent on this floor. Guest: received for the host's current floor, which may be one
        // that this guest has not loaded yet; only the host's NewFloor empties it.
        private static readonly List<ChestInfo> _chests = new List<ChestInfo>();

        // host
        private static readonly List<Pending> _pending = new List<Pending>();
        private static readonly List<ChestInfo> _awaitingElements = new List<ChestInfo>();
        private static readonly List<Vector2> _dropped = new List<Vector2>(); // their Start is still to come

        // guest
        private static readonly List<HeldChest> _held = new List<HeldChest>();
        private static readonly List<ChestInfo> _toCreate = new List<ChestInfo>();
        private static TreasureChest? _unanswered; // being started without an answer

        // Any side: since when a chest is there (Time.time), until it has shown its sparkle.
        private static readonly Dictionary<int, float> _appearing = new Dictionary<int, float>();
        private const float AppearsSec = 1f;
        private static readonly MethodInfo Sparkle = AccessTools.Method(typeof(TreasureChest), "PlaySpawnEffect");

#if DEBUG
        internal static int SparklesShown; // for last-moments
        // Since when this scene's floor is complete, in unscaled time; negative = not yet.
        internal static float GeneratedAt { get; private set; } = -1f;
        // Chests that could roll, on this floor so far.
        internal static int FinalCount { get; private set; }
#endif

        private static bool IsGuest => NetManager.IsConnected && !NetManager.IsHost;

        private static bool GuestFloorReady =>
            !LoadingScreen.loading && !SpawnSync.ClientGenActive &&
            NetManager.PendingSceneName == null && GameController.queuedLevelName == string.Empty;

        private static void Init(BepInEx.Configuration.ConfigFile cfg)
        {
            LevelGenerator.levelGeneratedEventHandlers += OnLevelGenerated;
            NetManager.Handle(MsgType.ChestKind, (from, data) => GuestReceive(data));
            WorldReplay.Served += (connId, slot) => SendAllTo(slot);
            Pump.Add(655, "chests", () => GuestTick());
        }

        private static void Patch(Harmony h)
        {
            h.Patch(AccessTools.DeclaredMethod(typeof(Destructible), "Awake"), postfix: new HarmonyMethod(typeof(ChestSyncPatch), nameof(StandsStill)));
            h.Patch(StartMethod,
                prefix: new HarmonyMethod(typeof(ChestSyncPatch), nameof(StartPrefix)),
                postfix: new HarmonyMethod(typeof(ChestSyncPatch), nameof(StartPostfix)),
                finalizer: new HarmonyMethod(typeof(ChestSyncPatch), nameof(StartFinalizer)));
            h.Patch(AccessTools.Method(typeof(TreasureChestElemental), "Start"),
                postfix: new HarmonyMethod(typeof(ChestSyncPatch), nameof(ElementalStartPostfix)));
            foreach (var type in new[] { typeof(TreasureChest), typeof(TreasureChestElemental), typeof(TreasureChestParty) })
            {
                h.Patch(AccessTools.DeclaredMethod(type, "Start"), postfix: new HarmonyMethod(typeof(ChestSyncPatch), nameof(Appears)));
                h.Patch(AccessTools.DeclaredMethod(type, "Break"), prefix: new HarmonyMethod(typeof(ChestSyncPatch), nameof(Opens)));
            }
            h.Patch(Sparkle, postfix: new HarmonyMethod(typeof(ChestSyncPatch), nameof(HasSparkled)));

            if (NetManager.IsHost) RecordExisting();
        }

        private static void OnSceneLoaded(string scene)
        {
            _pending.Clear();
            _awaitingElements.Clear();
            _dropped.Clear();
            _held.Clear();
            _appearing.Clear();
#if DEBUG
            GeneratedAt = -1f;
            FinalCount = 0;
#endif
            if (!NetManager.IsHost) return;
            _chests.Clear();
            NetManager.SendMsg(MsgType.ChestKind, ChestWire.NewFloorMessage());
        }

        private static void OnSessionEnd()
        {
            _chests.Clear();
            _toCreate.Clear();
            _held.Clear();
            // Of the floor that was left: OnSceneLoaded empties them only while connected.
            _pending.Clear();
            _awaitingElements.Clear();
            _dropped.Clear();
            _appearing.Clear();
        }

        private static void OnLevelGenerated()
        {
            foreach (var p in _pending)
            {
                if (p.HadParent && p.Parent == null) continue;
                Vector3 at = p.Parent != null ? p.Parent.TransformPoint(p.Local) : p.Local;
                p.Info.X = at.x;
                p.Info.Y = at.y;
                Send(p.Info);
            }
            _pending.Clear();
#if DEBUG
            GeneratedAt = Time.unscaledTime;
#endif
        }

        // ---- the sparkle ----

        private static void Appears(TreasureChest __instance)
        {
            if (NetManager.SessionActive && !__instance.opened && !ChestsAtRest.AreOld) _appearing[__instance.GetInstanceID()] = Time.time;
        }

        private static void HasSparkled(TreasureChest __instance)
        {
            _appearing.Remove(__instance.GetInstanceID());
#if DEBUG
            SparklesShown++;
#endif
        }

        // Of the game's code, or by the host's word (PropSync), which says when nothing is to be shown.
        private static void Opens(TreasureChest __instance)
        {
            if (__instance.destroyed || !_appearing.TryGetValue(__instance.GetInstanceID(), out float since)) return;
            if (Time.time - since < AppearsSec) Sparkle.Invoke(__instance, null);
            _appearing.Remove(__instance.GetInstanceID());
        }

        // ---- the game's Start ----

        private static void StandsStill(Destructible __instance)
        {
            if (IsGuest && __instance.GetType() == typeof(TreasureChest) && __instance.anim != null) __instance.anim.enabled = false;
        }

        private static bool StartPrefix(TreasureChest __instance, out float[]? __state)
        {
            __state = null;
            if (__instance.anim != null) __instance.anim.enabled = true;
            if (!IsGuest || !CanRoll(__instance)) return true;

            ChestInfo? info = GuestFloorReady ? Find(_chests, __instance) : null;
            if (info == null && __instance != _unanswered)
            {
                // Inactive: not visible, not hit, and its Update does not run before its Start.
                __instance.gameObject.SetActive(false);
                _held.Add(new HeldChest { Chest = __instance });
                return false;
            }

            ChestKind kind = info == null ? ChestKind.Plain : info.Kind;
            if (kind != ChestKind.Elemental) // that one follows, with its elements
                LogFinal(__instance.transform.position, $"kind={Name(kind)}");
            if (kind == ChestKind.Mimic && !info!.OwnMimic)
            {
                Object.Destroy(__instance.gameObject);
                return false;
            }

            __state = SetChances(kind == ChestKind.Party ? 2f : 0f,
                                 kind == ChestKind.Elemental ? 2f : 0f,
                                 kind == ChestKind.Mimic ? 2f : 0f);
            return true;
        }

        private static void StartFinalizer(float[]? __state)
        {
            if (__state != null) SetChances(__state[0], __state[1], __state[2]);
        }

        // Returns the chances until now.
        internal static float[] SetChances(float party, float elemental, float mimic)
        {
            var before = new[]
            {
                (float)PartyChance.GetValue(null), (float)ElementalChance.GetValue(null), (float)MimicChance.GetValue(null)
            };
            PartyChance.SetValue(null, party);
            ElementalChance.SetValue(null, elemental);
            MimicChance.SetValue(null, mimic);
            return before;
        }

        private static void StartPostfix(TreasureChest __instance)
        {
            // An elemental chest runs this method too, as its base.
            if (!NetManager.IsHost || __instance is TreasureChestElemental) return;
            Vector2 at = __instance.transform.position;
            // One of them: two enemies that fall side by side leave a chest each.
            int drop = Closest.IndexOf(_dropped, d => true, d => Vector2.Distance(d, at), SamePlaceRange);
            bool dropped = drop >= 0;
            if (dropped) _dropped.RemoveAt(drop);
            if (!dropped && !CanRoll(__instance)) return;

            var info = new ChestInfo { X = at.x, Y = at.y, Dropped = dropped };
            if (dropped) info.LootTable = __instance.lootTableName;
            info.Kind = Result(__instance, out info.OwnMimic);
            if (info.Kind == ChestKind.Elemental) _awaitingElements.Add(info); // its Start comes next
            else Submit(info, __instance);
        }

        private static void ElementalStartPostfix(TreasureChestElemental __instance)
        {
            if (NetManager.IsHost)
            {
                Vector2 at = __instance.transform.position;
                ChestInfo info = Find(_awaitingElements, __instance) ??
                                 new ChestInfo { Kind = ChestKind.Elemental };
                _awaitingElements.Remove(info);
                info.X = at.x;
                info.Y = at.y;
                info.Elements = ElementsOf(__instance);
                Submit(info, __instance);
            }
            else if (IsGuest)
            {
                ChestInfo? info = Find(_chests, __instance);
                if (info != null && info.Kind == ChestKind.Elemental) SetElements(__instance, info.Elements);
                LogFinal(__instance.transform.position, "kind=elemental elements=" + Names(ElementsOf(__instance)));
            }
        }

        // Whether the game's Start could make something else of this chest.
        private static bool CanRoll(TreasureChest chest)
        {
            if (chest.GetType() != typeof(TreasureChest) || chest.opened) return false;
            SetType.Invoke(chest, null);
            int type = (int)chest.chestType; // 0 normal, 1 small
            return type == 0 && !(chest.preventElemental && chest.preventMimic) ||
                   type == 1 && !chest.preventMimic;
        }

        // ---- host ----

        // From the host's enemy loot code: an enemy has just dropped a chest there. Guests drop
        // nothing themselves, so this chest is created on them.
        internal static void HostDropped(Vector2 at)
        {
            if (NetManager.IsHost) _dropped.Add(at);
        }

        // A chest that stays itself gets its compass marker at the end of Start. One that was
        // replaced returns before that, with the replacement already standing in its place.
        private static ChestKind Result(TreasureChest chest, out bool ownMimic)
        {
            ownMimic = false;
            if ((Object)CompassField.GetValue(chest) != null) return ChestKind.Plain;
            foreach (var other in Object.FindObjectsOfType<TreasureChest>())
            {
                if (other == chest || !SamePlace(other, chest)) continue;
                if (other is TreasureChestParty) return ChestKind.Party;
                if (other is TreasureChestElemental) return ChestKind.Elemental;
            }
            foreach (var mimic in Object.FindObjectsOfType<MimicEnemy>())
            {
                if (!SamePlace(mimic, chest)) continue;
                ownMimic = mimic.GetComponent<EnemyNetId>() == null; // not sent as an EnemySpawn
                return ChestKind.Mimic;
            }
            Plugin.Log.LogWarning($"[Chest] No result found for the chest at {chest.transform.position}.");
            return ChestKind.Plain;
        }

        // The host may have played on alone before the first guest came, without these patches.
        private static void RecordExisting()
        {
            foreach (var chest in Object.FindObjectsOfType<TreasureChest>())
            {
                Vector2 at = chest.transform.position;
                var info = new ChestInfo { X = at.x, Y = at.y };
                if (chest is TreasureChestParty) info.Kind = ChestKind.Party;
                else if (chest is TreasureChestElemental elemental)
                {
                    info.Kind = ChestKind.Elemental;
                    info.Elements = ElementsOf(elemental);
                    if (info.Elements.Length == 0) continue; // its Start is still to come
                }
                else if (!CanRoll(chest)) continue;
                Submit(info, chest);
            }
            foreach (var mimic in Object.FindObjectsOfType<MimicEnemy>())
            {
                Vector2 at = mimic.transform.position;
                bool own = mimic.GetComponent<EnemyNetId>() == null;
                Submit(new ChestInfo { Kind = ChestKind.Mimic, OwnMimic = own, X = at.x, Y = at.y }, mimic);
            }
        }

        private static void Submit(ChestInfo info, Component at)
        {
            if (!SpawnSync.HostGenActive)
            {
                Send(info);
                return;
            }
            Transform parent = at.transform.parent;
            _pending.Add(new Pending
            {
                Info = info,
                Parent = parent,
                HadParent = parent != null,
                Local = parent != null ? at.transform.localPosition : at.transform.position
            });
        }

        private static void Send(ChestInfo info)
        {
            _chests.Add(info);
            NetManager.SendMsg(MsgType.ChestKind, ChestWire.Write(info));
            string elements = info.Kind == ChestKind.Elemental ? " elements=" + Names(info.Elements) : "";
            LogFinal(new Vector2(info.X, info.Y), $"kind={Name(info.Kind)}{elements}");
        }

        private static void SendAllTo(int slot)
        {
            NetManager.SendToSlot(slot, MsgType.ChestKind, ChestWire.NewFloorMessage());
            var standing = SceneLook.All<TreasureChest>();
            foreach (var info in _chests)
            {
                // A dropped chest that was opened already is not created again for the newcomer.
                if (info.Dropped && !System.Array.Exists(standing, c => !c.destroyed && Find(_chests, c) == info)) continue;
                NetManager.SendToSlot(slot, MsgType.ChestKind, ChestWire.Write(info));
            }
        }

        // ---- guest ----

        private static void GuestReceive(byte[] data)
        {
            ChestInfo? info = ChestWire.Read(data);
            if (info == null)
            {
                _chests.Clear();
                _toCreate.Clear();
                return;
            }
            _chests.Add(info);
            // A dropped mimic arrives as an enemy.
            if (info.Dropped && info.Kind != ChestKind.Mimic) _toCreate.Add(info);
        }

        private static void GuestTick()
        {
            if (!IsGuest) return;
            if (!GuestFloorReady)
            {
                foreach (var held in _held) held.Since = -1f;
                return;
            }

            while (_toCreate.Count > 0)
            {
                ChestInfo info = _toCreate[0];
                _toCreate.RemoveAt(0);
                var made = (GameObject)Object.Instantiate(TreasureChest.Prefab, new Vector3(info.X, info.Y), Quaternion.identity);
                made.GetComponent<TreasureChest>().lootTableName = info.LootTable;
            }

            for (int i = _held.Count - 1; i >= 0; i--)
            {
                HeldChest held = _held[i];
                if (held.Chest == null) { _held.RemoveAt(i); continue; }
                if (held.Since < 0f) held.Since = Time.unscaledTime;
                bool answered = Find(_chests, held.Chest) != null;
                if (!answered && Time.unscaledTime - held.Since < AnswerTimeoutSec) continue;

                _held.RemoveAt(i);
                if (!answered)
                    Plugin.Log.LogWarning($"[Chest] The host sent nothing for the chest at {held.Chest.transform.position}; it stays plain.");
                _unanswered = answered ? null : held.Chest;
                held.Chest.gameObject.SetActive(true);
                try { StartMethod.Invoke(held.Chest, null); } // Unity calls Start only once
                finally { _unanswered = null; }
            }
        }

        private static void SetElements(TreasureChestElemental chest, byte[] elements)
        {
            var order = (ElementType[])OrderField.GetValue(chest);
            var icons = (SpriteRenderer[])OrderSpritesField.GetValue(chest);
            var sprites = (Sprite[])ElementSpritesField.GetValue(chest);
            for (int i = 0; i < elements.Length; i++)
            {
                order[i] = (ElementType)elements[i];
                icons[i].sprite = sprites[SpriteOfElement[elements[i]]];
            }
            OrderLengthField.SetValue(chest, elements.Length);
            ResetOrder.Invoke(chest, new object[] { true });
        }

        // ---- shared ----

        internal static byte[] ElementsOf(TreasureChestElemental chest)
        {
            var order = (ElementType[])OrderField.GetValue(chest);
            var elements = new byte[(int)OrderLengthField.GetValue(chest)];
            for (int i = 0; i < elements.Length; i++) elements[i] = (byte)order[i];
            return elements;
        }

        // The nearest one, and the newest of those at the same place.
        private static ChestInfo? Find(List<ChestInfo> list, Component at)
        {
            int found = Closest.LastOf(list, info => true, info => Vector2.Distance(new Vector2(info.X, info.Y), at.transform.position), SamePlaceRange);
            return found < 0 ? null : list[found];
        }

        private static bool SamePlace(Component a, Component b) =>
            Vector2.Distance(a.transform.position, b.transform.position) < SamePlaceRange;

        private static string Name(ChestKind kind) => kind.ToString().ToLowerInvariant();

        private static string Names(byte[] elements) =>
            string.Join(",", System.Array.ConvertAll(elements, e => ((ElementType)e).ToString()));

        private static void LogFinal(Vector2 at, string result)
        {
#if DEBUG
            FinalCount++;
#endif
            Plugin.Log.LogInfo(string.Format(CultureInfo.InvariantCulture, "[Chest] final scene={0} pos={1:F1},{2:F1} {3}",
                SceneManager.GetActiveScene().name, at.x, at.y, result));
        }
    }
}
