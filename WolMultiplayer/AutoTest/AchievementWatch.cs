#if DEBUG
using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // A test never unlocks a real achievement (SaveSandbox stops them all). This notes what would have come, on every screen of every run:
    //   note achievement <name> would come here | is held back: a friend's | not reached yet: <what the wizards carry and have>
    // each once. One that would have come although the own wizard has not done it is a fault of the run (achievements-own).
    internal static class AchievementWatch
    {
        private static readonly HashSet<string> _said = new HashSet<string>();
        private static readonly List<string> _given = new List<string>(), _held = new List<string>(), _wrong = new List<string>();
        private static readonly System.Reflection.FieldInfo Conditions = AccessTools.Field(typeof(AchievementManager), "reqDict"); // values of a private type

        /// <summary>What this player's account would have got since Forget, in order.</summary>
        internal static string Given => _given.Count == 0 ? "none" : string.Join(" ", _given.ToArray());
        internal static string Summary => $"would have come: {Given}; held back: {(_held.Count == 0 ? "none" : string.Join(" ", _held.ToArray()))}";
        internal static IEnumerable<string> Wrong => _wrong;

        /// <summary>For a scenario that looks at one step after the other. What was wrong stays.</summary>
        internal static void Forget()
        {
            _given.Clear();
            _held.Clear();
        }

        internal static void Asked(Achievement which, bool forced)
        {
            bool may = OwnAchievements.May(which);
            bool reached = forced || Reached(which);
            string says = !may ? "is held back: a friend's" : reached ? "would come here" : "not reached yet";
            string facts = Facts();
            if (reached)
            {
                var list = may ? _given : _held;
                if (!list.Contains(which.ToString())) list.Add(which.ToString());
                if (may && NetManager.SessionActive && !IsOwnDeed(which)) _wrong.Add($"{which} for {facts}");
            }
            if (_said.Add(which + says)) Plugin.Log.LogInfo($"[AUTOTEST] note achievement {which} {says}: {facts}");
        }

        private static bool Reached(Achievement which) =>
            Conditions.GetValue(null) is System.Collections.IDictionary all && all[which] is Delegate reached && (bool)reached.DynamicInvoke();

        // Looks at the wizard itself, not at what the mod or the game has counted.
        private static bool IsOwnDeed(Achievement which)
        {
            if (DeedOwner.OwnerOf(which.ToString()) != Deed.OneWizard) return true;
            var own = SessionLoadout.OwnWizard();
            if (own == null) return false;
            return which != Achievement.HoldFourCursed ? own.health.CurrentHealthValue > 0 || which == Achievement.HitSpellCombo : own.inventory.CursedCount >= 4;
        }

        private static string Facts()
        {
            var wizards = GameController.activePlayers ?? new Player[0];
            string all = string.Join(", ", wizards.Where(w => w != null && w.inventory != null && w.health != null && w.health.healthStat != null)
                .Select(w => $"slot {w.playerID} {w.health.CurrentHealthValue} health {w.inventory.CursedCount} cursed").ToArray());
            return $"own slot {(NetManager.SessionActive ? NetManager.OwnSlot : 0)}; {all}";
        }
    }
}
#endif
