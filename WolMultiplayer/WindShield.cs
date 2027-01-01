using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    /// <summary>
    /// A wind knight behind its air shield evades every blow. The first one makes it dash, and the shield stands until that dash is over; if it cannot dash, the shield breaks at once.
    /// The game asks whether the dash is ready, and on a guest no skill of an enemy ever is (EnemyPuppets.SkillReadyPrefix: which skill comes next is the host's choice). So a copy's
    /// shield always broke at the first evade, up to 0.4 s before the host's, and own blows were shown as hits (playthrough-earth 2026-12-30_14-49-56, 1006.1 and 1099.0 s).
    /// Now the host's word of the evade says whether its shield still stands (EvadePush.ShieldStands).
    /// Who else asks whether a skill is ready: tools/PatchCheck/SkillsReady.cs.
    /// </summary>
    [ModFeature]
    internal static class WindShield
    {
        private const float NewSec = 1f; // the next shield comes after 7 s at the earliest

        internal static readonly AccessTools.FieldRef<WindKnight, WindKnight.WindKnightAirShieldState> ShieldOf =
            AccessTools.FieldRefAccess<WindKnight, WindKnight.WindKnightAirShieldState>("airShieldState");
        private static readonly AccessTools.FieldRef<WindKnight.WindKnightAirShieldState, bool> IsUp =
            AccessTools.FieldRefAccess<WindKnight.WindKnightAirShieldState, bool>("evadeActive");
        private static bool _stays; // guest: the evade that is announced right now leaves the shield as it is

        private static void Patch(Harmony h)
        {
            h.Patch(AccessTools.DeclaredMethod(typeof(WindKnight.WindKnightAirShieldState), "BreakShield"), prefix: new HarmonyMethod(typeof(WindShield), nameof(MayBreak)));
            h.Patch(AccessTools.DeclaredMethod(typeof(WindKnight.WindKnightAirShieldState), "ExecuteSkill"), postfix: new HarmonyMethod(typeof(WindShield), nameof(Raised)));
        }

        internal static bool Stands(Entity? entity) => entity is WindKnight knight && ShieldOf(knight) is { } shield && IsUp(shield);

        private static bool MayBreak() => !_stays;

        /// <summary>Guest: the host's has evaded a blow.</summary>
        internal static void Evaded(Entity target, bool stands)
        {
            // The copy raises its shield a little later than the host's: it breaks as soon as it is up.
            if (!stands && target is WindKnight && !Stands(target) && EnemyStateSync.IdOf(target.fsm) is EnemyNetId copy) copy.ShieldOverAt = Time.time;
            _stays = stands;
            try
            {
                target.health.AnnounceEvadeEvent();
            }
            finally
            {
                _stays = false;
            }
        }

        private static void Raised(WindKnight ___parent)
        {
            if (!NetManager.IsConnected || NetManager.IsHost || !(EnemyStateSync.IdOf(___parent.fsm) is EnemyNetId copy) || Time.time - copy.ShieldOverAt > NewSec) return;
            copy.ShieldOverAt = float.NegativeInfinity;
            ___parent.health.AnnounceEvadeEvent();
        }
    }
}
