using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Which way a wizard looks. Each screen works it out from the input, and that is not sent as a rule: the game changes the
    // picture when the direction changes, so one written over it in every frame would leave the old picture. Three cases
    // need the host, and one a rule:
    //   - A blow turns the wizard towards the attacker, as seen from where it stands. Near a diagonal a few centimeters decide, so
    //     the screens differed for the whole stun and after it, until its player walked again. The hit now says the way.
    //   - Whatever else left it looking another way (a very short step that one screen did not see): once it has stood
    //     like that for a while it turns. At once if it has just risen: nobody has turned it yet, and all four wizards of a new versus round
    //     stood sideways for a quarter of a second (versus-result 2026-12-28).
    //   - The slide at the end of a run never turns, so a copy that missed the last step to the side slid the wrong way to its end.
    //   - A cast or a dash exactly on a diagonal (two keys at once): rounding decided whether it looks sideways or up. Now sideways, as
    //     the game's own walk does on a diagonal.
    internal static class WizardFacing
    {
        private static readonly CopyFacing[] _watch = NewWatches();
        internal static int Turned { get; private set; } // for the log and scenarios
        internal static int TakenBack { get; private set; }

        // Guest: the way that the hit being shown turned the host's wizard.
        internal static FacingDirection? OfTheHit;

        private static CopyFacing[] NewWatches()
        {
            var all = new CopyFacing[NetManager.MaxSlots];
            for (int i = 0; i < all.Length; i++) all[i] = new CopyFacing();
            return all;
        }

        /// <summary>Another wizard in this slot, or none: no turn, press or wait of the last one counts for it.</summary>
        internal static void ForgetSlot(int slot) => _watch[slot] = new CopyFacing();

        // After Health.SetHurtDirection. The state that shows the blow comes after it and takes its picture by this.
        internal static void HurtDirectionPostfix(Entity ___entityScript)
        {
            if (OfTheHit is FacingDirection way && ___entityScript is Player) ___entityScript.facingDirection = way;
            if (___entityScript is Player struck) PressFacing.IsStruck(struck.playerID);
        }

        // An own hit on another wizard, shown at once, needs nothing here: HitEffects makes whom it hits invulnerable for it, and the game leaves TakeDamage before it turns anybody.

        // After Entity.FaceTarget, by which every cast turns its wizard.
        internal static void FaceTargetPostfix(Entity __instance, Vector3 targetPosition, bool useHurtBox, ref FacingDirection __result)
        {
            if (!NetManager.SessionActive || !(__instance is Player) || __result == FacingDirection.Left || __result == FacingDirection.Right) return;
            Vector2 way = targetPosition - (useHurtBox ? __instance.hurtBoxTransform : __instance.transform).position;
            if (!CopyFacing.IsDiagonal(way.x, way.y)) return;
            __instance.isFacingRight = way.x > 0f;
            __instance.facingDirection = __result = way.x > 0f ? FacingDirection.Right : FacingDirection.Left;
        }

        /// <summary>Guest, with each news of the host about this wizard.</summary>
        /// <param name="applied">the newest input of its player that this news includes</param>
        internal static void Follow(Player wizard, FacingDirection host, bool own, ushort applied)
        {
            PressFacing.HostSays(wizard.playerID, host);
            if (wizard.fsm == null || wizard.anim == null) return;
            string picture = CopyFacing.PictureOf(wizard.fsm.currentStateName);
            var here = wizard.facingDirection;
            if (_watch[wizard.playerID].WasTakenBack((int)here, Time.unscaledTime))
            {
                TakenBack++;
                Diagnostics.SyncRecorder.Feel("turnTakenBack", wizard.playerID);
                ThrottledLog.Info("wizard-turned-back", $"[Sync] P{wizard.playerID} was turned and looks {here} again within a second ({TakenBack} of {Turned} turns).");
            }
            var watch = _watch[wizard.playerID];
            MendPicture(wizard, picture, watch);
            bool left = watch.IsLeftFromACast(picture, (int)here, (int)host, applied);
            if (!(own ? watch.IsOwnWrong(picture, (int)here, (int)host, Time.unscaledTime, NetManager.LastInputSeq, applied)
                    : watch.IsWrong(picture, (int)here, (int)host, Time.unscaledTime, CopyFacing.Friend)) && !left) return;
            Turn(wizard, picture, host);
            Turned++;
            _watch[wizard.playerID].Turned((int)here, Time.unscaledTime);
            ThrottledLog.Info("wizard-turned", $"[Sync] P{wizard.playerID} looked {here} here and {host} on the host while {wizard.fsm.currentStateName}; turned ({Turned} so far).");
        }

        /// <summary>With the picture that it shows, if that is this one.</summary>
        internal static void Turn(Player wizard, string picture, FacingDirection way)
        {
            var before = wizard.facingDirection;
            wizard.facingDirection = way; // the game mirrors the picture by this
            if (wizard.anim == null || picture.Length == 0) return;
            var shown = wizard.anim.GetCurrentAnimatorStateInfo(0);
            if (shown.IsName(picture + Side(before))) wizard.anim.Play(picture + Side(way), 0, shown.normalizedTime);
        }

        private static readonly string[] Sides = { "Up", "Right", "Down" };

        private static void MendPicture(Player wizard, string picture, CopyFacing watch)
        {
            string side = Side(wizard.facingDirection), seen = "";
            if (System.Array.IndexOf(Sides, side) < 0 || picture.Length == 0 || picture == CopyFacing.Fallen || CopyFacing.KeepsItsPicture(wizard.fsm.currentStateName)) return;
            var shown = wizard.anim.GetCurrentAnimatorStateInfo(0);
            foreach (string one in Sides)
                if (shown.IsName(picture + one)) seen = one;
            if (!watch.ShowsAnOldSide(seen, side, Time.frameCount)) return;
            wizard.anim.Play(picture + side, 0, shown.normalizedTime);
            ThrottledLog.Info("wizard-old-side", $"[Sync] P{wizard.playerID} looked {side} and still showed {picture}{seen}: put right.");
        }

        /// <summary>
        /// Host, in every frame, for another player's wizard that stands. ComeToStand may turn it in the frame in which its cast ended: the animator still shows the cast, so Turn finds no picture
        /// to change, and the one of the old side comes up after it. Guests look at the picture with each news, here nobody did: it stood with its face to the front for 6.5 s on the host's
        /// screen and sideways on all others (clear-view-4p at 120 2027-01-02_01-23-42, 56.4 s).
        /// </summary>
        internal static void MendStanding(Player wizard)
        {
            if (wizard.anim != null) MendPicture(wizard, CopyFacing.PictureOf("Idle"), _watch[wizard.playerID]);
        }

        /// <summary>Guest: the host's wizard did not cast with this press, which turned the one here.</summary>
        internal static void CastNeverWas(Player wizard, ushort press) => _watch[wizard.playerID].CastNeverWas((int)wizard.facingDirection, press);

        /// <summary>A wizard that stands shows its back or its side as it looks, whatever a scene that was cut made it show.</summary>
        internal static void StandAsItLooks(Player wizard)
        {
            if (wizard.anim != null && wizard.fsm != null && CopyFacing.PictureOf(wizard.fsm.currentStateName) == "Idle") wizard.anim.Play("Idle" + Side(wizard.facingDirection), 0, 0f);
        }

        /// <summary>Guest: the blow found the copy falling already, so the game turned it and gave it no picture of the blow. The host's wizard was struck first and took that with it into the
        /// fall. Here it lay to its old side for 94 ms, and mirrored no more, until MendPicture came (leap-strike 2026-12-29_20-31-42, 101.7 s).</summary>
        internal static void StruckAsItFell(Player wizard)
        {
            if (wizard.anim == null) return;
            wizard.anim.Play("Hurt" + Side(wizard.facingDirection), 0, 0f);
            wizard.anim.Update(0f); // the animators of this frame have run
        }

        // The game has no picture for the left: it mirrors the one for the right.
        private static string Side(FacingDirection way) => (way == FacingDirection.Left ? FacingDirection.Right : way).ToString();
    }
}
