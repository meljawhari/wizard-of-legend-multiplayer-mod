using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The Chaos Weapons around a wizard stand on half a ring behind it, 2 units away. Eight times a second the game asks the body for its speed and takes the direction alone, however slow the
    // body is. In a crowd the enemies push the host's wizard, and a guest's copy is led after it: at the same moment the one went down by 0.2 units and the other up, so the two rings stood on
    // opposite sides, and a weapon that was let go then set off up to 3.6 units from the host's (clear-view 2027-01-01_21-54-18, 52.0, 53.1 and 64.4 s; _21-21-16, 69.0 s: the rings for 123 and
    // 303 degrees). Where the wizard walks evenly they agreed within 0.1.
    // So the host says for which way the ring stands as that changes (Network/RingWords.cs), and a guest's stands for the same. Only the own wizard goes by its own body while its player walks or
    // dashes: both screens have that from the same buttons, and here it is seen at once. StepWays asks here in place of the body.
    [ModFeature]
    internal static class WeaponRing
    {
        private const string Arcana = "UseChaosWeapons";
        private static readonly AccessTools.FieldRef<Player.UseChaosWeapons, Vector2> StandsFor = AccessTools.FieldRefAccess<Player.UseChaosWeapons, Vector2>("curDirVec");
        private static readonly System.Reflection.MethodInfo Turn = AccessTools.DeclaredMethod(typeof(Player.UseChaosWeapons), "WhileBuffActive");

        private static readonly RingWords _words = new RingWords(NetManager.MaxSlots);

        private static void Init(BepInEx.Configuration.ConfigFile cfg) => NetManager.Handle(MsgType.RingWay, (from, data) => Hear(RingWayWire.Read(data, out int slot), slot));

        private static void Patch(Harmony h) => h.Patch(Turn, postfix: new HarmonyMethod(typeof(WeaponRing), nameof(HasTurned)));

        private static void OnSceneLoaded(string scene) => _words.Clear();
        private static void OnSessionEnd() => _words.Clear();

        private static void HasTurned(Player.UseChaosWeapons __instance)
        {
            if (!NetManager.IsConnected || !NetManager.IsHost || __instance.parent == null) return;
            int slot = __instance.parent.playerID;
            var way = StandsFor(__instance);
            byte heading = Heading.Of(way.x, way.y);
            if (slot >= 0 && slot < NetManager.MaxSlots && _words.Tells(slot, heading, Time.time)) NetManager.SendMsg(MsgType.RingWay, RingWayWire.Write(slot, heading));
        }

        // The ring turns at once, not at its next look, which may be an eighth of a second away.
        private static void Hear(byte heading, int slot)
        {
            _words.Hear(slot, heading, Time.time);
            ThrottledLog.Info("weapon-ring", $"[Weapons] the ring of P{slot} stands for way {heading} of {Heading.Steps}, as the host's", burst: 5);
            var wizard = GameController.playerScripts[slot];
            if (wizard != null && wizard.skillsDict != null && wizard.skillsDict.TryGetValue(Arcana, out var arcana) && arcana is Player.UseChaosWeapons weapons) Turn.Invoke(weapons, null);
        }

        /// <summary>Guest: the way for which the host's ring of this wizard stands. False: none is told, or the own wizard goes by itself.</summary>
        internal static bool IsTold(Player wizard, out Vector2 way)
        {
            way = Vector2.zero;
            int slot = wizard.playerID;
            byte heading = _words.Of(slot, Time.time);
            if (slot == NetManager.OwnSlot && _words.GoesByItself(Walks(wizard), Time.time) || heading == 0) return false;
            Heading.Read(heading, out float x, out float y);
            way = new Vector2(x, y);
            return true;
        }

        private static bool Walks(Player own) => own.fsm != null && (own.fsm.currentStateName == "Run" || own.fsm.currentState is Player.SkillState arcana && arcana.isDash);
    }
}
