using System.Collections;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The relic OutOfCombatCrit makes the first arcana after 7 s without one hit critically, and shows by its mark whether it is ready. It goes by the casts of its own screen. The host's wizard was
    // frozen 17 ms after it had begun a cast: the guests' copies never began it, and their relic went off with the next arcana (moments-random 2026-12-31_17-05-00, 342.8 s). The other way round, an
    // own cast that the host's wizard never began left the player's mark dark, and the next arcana hit critically all the same. Now the host says of each cast whether the relic went off with it, by
    // the name of that cast (Network/CastRest.cs), and a cast that never was gives the rest back (LateShots).
    [ModFeature]
    internal static class CastRestSync
    {
        private static readonly System.Reflection.MethodInfo Increase = AccessTools.DeclaredMethod(typeof(OutOfCombatCrit), "IncreaseCrit");

        private static readonly RestBook[] _books = Enumerable.Range(0, NetManager.MaxSlots).Select(_ => new RestBook()).ToArray(); // guest
        private static readonly BonusBefore[] _before = Enumerable.Range(0, NetManager.MaxSlots).Select(_ => new BonusBefore()).ToArray(); // guest: how long it rested yet before each cast
        private static readonly Coroutine?[] _given = new Coroutine?[NetManager.MaxSlots]; // guest: the bonus of a cast that has not begun here

        private static void Init(BepInEx.Configuration.ConfigFile cfg) => NetManager.Handle(MsgType.CastRest, (from, data) => Hear(CastRest.Read(data)));

        private static void Patch(Harmony h) =>
            h.Patch(AccessTools.DeclaredMethod(typeof(OutOfCombatCrit), "OnSkillUse"), prefix: new HarmonyMethod(typeof(CastRestSync), nameof(Begins)));

        private static void OnSessionEnd()
        {
            foreach (var book in _books) book.Clear();
            foreach (var before in _before) before.Clear();
            System.Array.Clear(_given, 0, _given.Length);
#if DEBUG
            PutBack = 0;
#endif
        }

        internal static OutOfCombatCrit? Of(Player? wizard) => wizard?.inventory?.GetItem(OutOfCombatCrit.staticID) as OutOfCombatCrit;

        // The game asks for no basic arcana, dash or signature.
        private static void Begins(OutOfCombatCrit __instance, Player.SkillState? __0)
        {
            if (!NetManager.IsConnected || __0?.parent == null || __0.isBasic || __0.isDash || __0.isUltimate) return;
            var wizard = __0.parent;
            var cast = LateShots.CastOf(__0);
            int slot = wizard.playerID;
            if (!cast.IsKnown || slot < 0 || slot >= _books.Length) return;
            float left = TimedRelics.RestLeft(__instance);
            if (NetManager.IsHost)
            {
                NetManager.SendMsg(MsgType.CastRest, new CastRest { Slot = (byte)slot, Cast = cast, WentOff = left <= 0f }.Write());
                return;
            }
            bool goes = _books[slot].Begins(cast, left <= 0f, out bool wasTold);
            if (wasTold && goes) TakeOff(wizard, __0); // the game's own method puts it on again, for as long as this cast lasts
            else _before[slot].Begins(cast, 1f, left, Time.time);
            if (goes && left > 0f) TimedRelics.EndRest(__instance);
            else if (!goes && left <= 0f) TimedRelics.BeginRest(__instance);
        }

        private static void Hear(CastRest told)
        {
            if (NetManager.IsHost || LoadingScreen.loading) return;
            var wizard = GameController.playerScripts[told.Slot];
            var put = _books[told.Slot].Hear(told.Cast, told.WentOff);
            if (put == RestBook.Put.Nothing || wizard == null || !wizard.isActiveAndEnabled || !(Of(wizard) is OutOfCombatCrit relic)) return;
            var arcana = wizard.assignedSkills[told.Cast.Skill];
            if (put == RestBook.Put.Missed) TimedRelics.RestAnew(relic);
            if (arcana?.skillData != null)
            {
                if (put == RestBook.Put.Off) TakeOff(wizard, arcana);
                else if (told.WentOff) _given[told.Slot] = wizard.StartCoroutine((IEnumerator)Increase.Invoke(relic, new object[] { arcana }));
            }
            ThrottledLog.Info("cast-rest", $"[Relic] {relic.ID} of P{told.Slot}: {(told.WentOff ? "went off" : "rested")} on the host with cast {told.Cast.Number} of press {told.Cast.Press} of skill {told.Cast.Skill}, here {put}", burst: 5);
        }

        private static void TakeOff(Player wizard, Player.SkillState arcana)
        {
            if (_given[wizard.playerID] != null) wizard.StopCoroutine(_given[wizard.playerID]);
            _given[wizard.playerID] = null;
            arcana.skillData.RemoveMod(StatData.critChStr, OutOfCombatCrit.staticID); // the game's own routine takes it off once more later, which does nothing
        }

        /// <summary>Guest: the host's wizard never made this cast. later: nor any other with its press.</summary>
        internal static void NeverWas(Player wizard, int skill, ushort press, bool later, int number)
        {
            System.Predicate<CastId> which = cast => cast.Skill == skill && cast.Press == press && (later || cast.Number == number);
            bool went = _books[wizard.playerID].NeverWas(which), changes = _before[wizard.playerID].NeverWas(which, Time.time, out _, out float left);
            if (!(Of(wizard) is OutOfCombatCrit relic)) return;
            if (went && wizard.assignedSkills[skill]?.skillData != null) TakeOff(wizard, wizard.assignedSkills[skill]);
            if (!changes) return;
            TimedRelics.RestFor(relic, left);
#if DEBUG
            PutBack++;
#endif
            ThrottledLog.Info("rest-back", $"[Shots] P{wizard.playerID}: its relic for the first arcana after a rest is as before the cast that never was, {(left > 0f ? $"it rests for {left:F2} s" : "ready")}", burst: 5);
        }

#if DEBUG
        internal static int PutBack; // for cast-rest
        internal static float CritOf(Player wizard, int skill) => wizard.assignedSkills[skill].skillData.GetValue<float>(StatData.critChStr, -1);
#endif
    }
}
