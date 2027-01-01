using System;
using System.Collections.Generic;
using System.Linq;

namespace WolMultiplayer
{
    // Arcana whose cooldown the game begins only after their cast, as what they made is gone or their buff ends. If the host says how long such a one has to rest while that is
    // still to come here, the game would begin the whole cooldown over it (ArcanaRest). All others begin it while they are cast. tools/PatchCheck/LateCooldowns.cs reads the
    // game's arcana and fails if one is missing here.
    internal static class LateCooldowns
    {
        internal static readonly Dictionary<Type, Func<Player.SkillState, bool>> StillOut = new Dictionary<Type, Func<Player.SkillState, bool>>
        {
            { typeof(Player.UseBuffSkill), arcana => ((Player.UseBuffSkill)arcana).buffIsActive },
            { typeof(Player.UseSeekers), arcana => ((Player.UseSeekers)arcana).SeekersActive },
            { typeof(Player.UseVoidShift), arcana => LastingThings.CooldownComesIn(arcana) != null },
            { typeof(Player.UseVortexOrbital), arcana => LastingThings.CooldownComesIn(arcana) != null },
            { typeof(Player.UseWhirlingAxe), arcana => LastingThings.CooldownComesIn(arcana) != null },
        };

        /// <summary>The game has yet to begin the cooldown of the cast that this wizard is in, or was in last.</summary>
        internal static bool IsToCome(Player.SkillState arcana) => arcana.cooldownRef.Ready
            && (ReferenceEquals(arcana.parent.fsm?.currentState, arcana) || IsOut(arcana));

        /// <summary>What this arcana made is still there, or its buff runs, and only then its cooldown begins.</summary>
        internal static bool IsOut(Player.SkillState arcana) => StillOut.Any(kind => kind.Key.IsInstanceOfType(arcana) && kind.Value(arcana));
    }
}
