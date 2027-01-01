using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The Bolt Claymore goes off at a second press of its button, and so do the chaos swords that stick in somebody. The game listens only for a while: from 0.25 s after the cast on,
    // or for 1.75 s. Each screen went by its own clock: a player who pressed right after the quarter of a second set it off on its own screen, and the host's copy, a little later
    // with its cast, had not listened yet and never heard of the press again. Or it was heard there and had been too early here. (Read in the game's code.)
    // Now the player's own screen says that the press counted, and the copies go by that word alone.
    [ModFeature]
    internal static class SecondPresses
    {
        private sealed class Wait
        {
            internal byte Kind;
            internal FieldInfo Arcana = null!, Parent = null!;
        }

        private static readonly Dictionary<Type, Wait> _listeners = new Dictionary<Type, Wait>();
        private static readonly ToldPress[,] _told = new ToldPress[NetManager.MaxSlots, SecondPressWire.Kinds];
        private static readonly AccessTools.FieldRef<Player.ShootBoltClaymore, BoltClaymore?> Mine = AccessTools.FieldRefAccess<Player.ShootBoltClaymore, BoltClaymore?>("currentBC");
        private static readonly AccessTools.FieldRef<BoltClaymore, bool> WentOff = AccessTools.FieldRefAccess<BoltClaymore, bool>("detonated");
        private static FieldInfo _swordsGo = null!;
        private static bool _byWord, _pressed;

        private static void Init(BepInEx.Configuration.ConfigFile cfg) => NetManager.Handle(MsgType.SecondPress, (from, data) =>
        {
            byte kind = SecondPressWire.Read(data, NetManager.MaxSlots, out int slot);
            _told[slot, kind].Hear(Time.time);
        });

        private static void Patch(Harmony h)
        {
            var on = new HarmonyMethod(typeof(SecondPresses), nameof(Listens));
            var after = new HarmonyMethod(typeof(SecondPresses), nameof(HasListened));
            foreach (var arcana in new[] { typeof(Player.ShootBoltClaymore), typeof(Player.UseChaosSwordSummon) })
            {
                var wait = AccessTools.FirstInner(arcana, type => type.Name.StartsWith("<HandleDetonation>", StringComparison.Ordinal));
                bool swords = arcana == typeof(Player.UseChaosSwordSummon);
                _listeners[wait] = new Wait { Kind = swords ? SecondPressWire.Swords : SecondPressWire.Claymore, Arcana = AccessTools.Field(wait, "$this"), Parent = AccessTools.Field(arcana, "parent") };
                if (swords) _swordsGo = AccessTools.Field(wait, "<allowDetonate>__0");
                h.Patch(AccessTools.DeclaredMethod(wait, "MoveNext"), prefix: on, finalizer: after);
            }
        }

        private static void OnSessionEnd()
        {
            Array.Clear(_told, 0, _told.Length);
            _byWord = _pressed = false;
            _slot = _kind = 0;
        }

        private static bool IsSetOff(object wait, object arcana) =>
            arcana is Player.ShootBoltClaymore shot ? Mine(shot) is BoltClaymore mine && WentOff(mine) : (bool)_swordsGo.GetValue(wait);

        // __state: the claymore in question, which the game forgets as it sets it off; or the wait of the swords. Null: not the own wizard's.
        private static void Listens(object __instance, out object? __state)
        {
            __state = null;
            if (!NetManager.IsConnected || !_listeners.TryGetValue(__instance.GetType(), out var wait)) return;
            object arcana = wait.Arcana.GetValue(__instance);
            int slot = arcana == null || !(wait.Parent.GetValue(arcana) is Player wizard) ? -1 : wizard.playerID;
            if (slot < 0 || slot >= NetManager.MaxSlots) return;
            if (slot != NetManager.OwnSlot)
            {
                _byWord = true;
                _slot = slot;
                _kind = wait.Kind;
                return;
            }
            if (arcana is Player.ShootBoltClaymore shot) __state = Mine(shot) is BoltClaymore mine && !WentOff(mine) ? mine : null;
            else if (!IsSetOff(__instance, arcana!)) __state = __instance;
        }

        private static int _slot;
        private static byte _kind;

        private static void HasListened(object? __state)
        {
            _byWord = _pressed = false;
            // Only the press sets one off inside of the wait. What has gone off by itself had done so before.
            bool counted = __state is BoltClaymore mine ? WentOff(mine) : __state != null && (bool)_swordsGo.GetValue(__state);
            if (counted) NetManager.SendMsg(MsgType.SecondPress, SecondPressWire.Write(NetManager.OwnSlot, __state is BoltClaymore ? SecondPressWire.Claymore : SecondPressWire.Swords));
        }

        /// <summary>For the buttons of another player's wizard (InputInjector): the wait for a second press runs right now, and goes by its player's word.</summary>
        internal static bool ByWord(out bool pressed)
        {
            if (_byWord && !_pressed) _pressed = _told[_slot, _kind].Take(Time.time);
            pressed = _byWord && _pressed;
            return _byWord;
        }
    }
}
