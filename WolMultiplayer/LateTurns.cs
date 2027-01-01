using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The game has no pictures for the left: at the end of Entity.Update it mirrors those for the right. A guest shows the host's word after all updates of a
    // frame, so whom a blow, a new state or a turn sets to the other side was drawn with its new picture and its old mirror for one frame: a wizard struck from
    // the left fell to the right for 30 ms (roles 2026-12-29_18-50-15, 37.4 s). Mirrored once more after all of that, by the game's own method.
    // A wizard's new picture is brought along: its animator has run in this frame too, and the old one was drawn once the wrong way round. A wizard that died lying to the left showed
    // its stun to the right for 31 to 82 ms, because the game turns the dead to the right (soak-versus-4p 2026-12-29_22-02-09, 335.3, 823.3 and 1074.9 s).
    // The host's own game has the same fault: whoever is struck by one that updates after it has the new picture and the old mirror until its next update. A Heroic Leap of the
    // guest's that landed showed the host's wizard lying to the right for one frame, the guest to the left (spells-versus-air-guest 2026-12-30_13-05-47, 122.0 s: 81 ms).
    // Not an enemy whose new picture comes only with the next frame: its old one would be turned (LateMirror). The game mirrors it then, before that picture is drawn.
    [ModFeature]
    internal static class LateTurns
    {
        // Behind everything that turns somebody, before the recorder looks.
        private static void Init(BepInEx.Configuration.ConfigFile cfg) => Pump.Add(993, "late turns", Tick);

        private static void Tick()
        {
            if (!NetManager.IsConnected) return;
            var wizards = GameController.playerScripts;
            if (wizards != null)
                foreach (var wizard in wizards)
                    if (Mirror(wizard) && Shows(wizard, out _, out _)) wizard.anim.Update(0f);
            if (NetManager.IsHost) return; // its enemies are not copies
            foreach (var puppet in EnemyStateSync.Puppets)
                if (puppet != null && puppet.IsMirrored && IsWrong(puppet.Entity) // the animator is asked last: that is slow, and hardly any copy is wrong
                    && !(Shows(puppet.Entity, out int picture, out float at) && puppet.Mirror.Waits(UnityEngine.Time.frameCount, picture, at))) puppet.Entity.SetXScale();
        }

        /// <summary>Which picture its animator shows, and how far it is.</summary>
        internal static bool Shows(Entity? who, out int picture, out float at)
        {
            picture = 0;
            at = 0f;
            var anim = who == null ? null : who.anim;
            if (anim == null || !anim.isActiveAndEnabled || anim.runtimeAnimatorController == null || anim.layerCount == 0) return false;
            var state = anim.GetCurrentAnimatorStateInfo(0);
            picture = state.fullPathHash;
            at = state.normalizedTime;
            return true;
        }

        private static bool IsWrong(Entity? who) =>
            who != null && who.isActiveAndEnabled && LateMirror.IsWrong(who.transform.localScale.x, who.facingDirection == FacingDirection.Left);

        private static bool Mirror(Entity? who)
        {
            if (!IsWrong(who)) return false;
            who!.SetXScale();
            return true;
        }
    }
}
