using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Whirlwind, Whirlpool, Frost Surf, a dash and what is charged go by the stick for walking, and with that at rest to where the wizard looks. A blow
    // that one screen has seen and the other has not turns the wizard on one of them only. A signature goes off out of a stun: the host's Whirlwind went
    // to the right and the guests' up, 4.2 units apart in the end (moments-3 2026-12-29_12-07-51, 145.0 s). The aim of such a press says where the own
    // wizard looks (InputCapture), but these arcana do not ask for the aim. So the press says that by itself too, and in the frame of the press the
    // wizard on every other screen looks there before the game asks.
    // Whirlwind, Frost Surf, a charge and a dash that is charged ask again as they go on. Frost Surf looks where it heads, and with the stick at rest it heads where it
    // looks: let go halfway between two of the four ways, it swings to one of them, and a step or two of difference decided which on each screen by itself.
    // So every input says where the own wizard looks now, and that counts in all frames but that of a press.
    // The same for what asks for the aim, with that at rest. The stick is only sent as it is now, and a push of one message can come and go between two looks of the game here, or be
    // lost on the way: a wizard turned to the right in the middle of its Sonic Boom, and the host's never did (soak-coop-3p 2026-12-30_08-35-52, 638.2 s).
    // And after it: a run of one frame turns nobody in the game, one of two frames does, and that is chance on each screen. The host's wizard then looked another way than its player's, and
    // after 0.15 to 0.4 s the player's own was turned to where the host's looked (15 times in nine runs of 29 and 30 December). So the host's looks where its player's does as it comes to stand.
    // The host's own wizard is its player's own, and the guests' copies of it had the same chance: they stood another way for 0.1 to 0.2 s, until the host's news turned them, in 7 of 8 looks at four such
    // pushes of one run (playthrough 2026-12-30_14-26-02, 129.5, 246.2, 425.9 and 898.8 s). So there too, and for another
    // guest's wizard as soon as the host's news says the same (PressLook.IsRightHere).
    [ModFeature]
    internal static class PressFacing
    {
        private static void Init(BepInEx.Configuration.ConfigFile cfg) => Pump.Add(290, "wizards that come to stand", ComeToStand); // the news of the host goes out at 300

        private static void Patch(Harmony h)
        {
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(PressFacing), name);
            h.Patch(AccessTools.DeclaredMethod(typeof(Player), nameof(Player.GetInputVector), new[] { typeof(bool), typeof(bool), typeof(bool) }), prefix: Own(nameof(LooksWhereItsPlayerDid)), postfix: Own(nameof(DidNotAim)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.MeleeAttackState), nameof(Player.MeleeAttackState.MovementCheck)), postfix: Own(nameof(DidNotStep)));
            // These ask in every frame, only to show the aim. They turn nobody.
            h.Patch(AccessTools.DeclaredMethod(typeof(PlayerMarker), nameof(PlayerMarker.Update)), prefix: Own(nameof(BeginsToShow)), finalizer: Own(nameof(HasShown)));
            h.Patch(AccessTools.DeclaredMethod(AccessTools.Inner(typeof(LaserSightItem), "<FollowAimVector>c__Iterator0"), "MoveNext"), prefix: Own(nameof(BeginsToShow)), finalizer: Own(nameof(HasShown)));
        }

        private static bool _onlyShows;

        private static void BeginsToShow()
        {
            if (NetManager.IsConnected || NetManager.IsHost) _onlyShows = true;
        }

        private static void HasShown() => _onlyShows = false;

        private static readonly PressLook.ComesToStand[] _stands = new PressLook.ComesToStand[NetManager.MaxSlots];
        private static readonly byte[] _hosts = new byte[NetManager.MaxSlots]; // guest: where each wizard looks by the host's news

        /// <summary>Guest, with each news of the host.</summary>
        internal static void HostSays(int slot, FacingDirection way) => _hosts[slot] = way > FacingDirection.Left ? (byte)0 : (byte)(1 + (int)way);

#if DEBUG
        internal static Vector2 MissedAim;  // step-ways: another's wizard is never seen to aim this way
        internal static Vector2 WalksInstead; // likewise: it walks this way whenever its player walks
#endif

        /// <summary>A blow has just turned this wizard, or cold caught it as it looked: it looks there, on the host as on the guests, and not where its player's looked before.</summary>
        internal static void IsStruck(int slot)
        {
            if (NetManager.SessionActive && slot >= 0 && slot < _stands.Length) _stands[slot].IsStruck(Time.unscaledTime);
        }

        private static void ComeToStand()
        {
            if (!NetManager.IsHost && !NetManager.IsConnected) return;
            for (int slot = 0; slot < _stands.Length && slot < GameController.playerScripts.Length; slot++)
            {
                var wizard = GameController.playerScripts[slot];
                if (wizard == null || wizard.fsm == null || wizard.inputDevice == null || slot == InputCapture.LocalSlot)
                {
                    _stands[slot] = default(PressLook.ComesToStand);
                    continue;
                }
                string state = wizard.fsm.currentStateName;
                if (NetManager.IsHost && state == "Idle") WizardFacing.MendStanding(wizard);
                bool goesOn = wizard.fsm.currentState is Player.SkillState || state == "Run" || state == "PlayerSlide";
                byte looks = NetManager.LooksOf(slot);
                if (!_stands[slot].Follows(looks, wizard.inputDevice.GetMoveVector() == Vector2.zero, state == "Idle", goesOn && !NetManager.PressIgnored(slot), Time.unscaledTime)
                    || !PressLook.Counts(looks) || !PressLook.IsRightHere(NetManager.IsHost, slot, looks, _hosts[slot]) || (FacingDirection)(looks - 1) == wizard.facingDirection) continue;
                ThrottledLog.Info("stands-facing", $"[InputRelay] the wizard in slot {slot} came to stand and looks {(FacingDirection)(looks - 1)} on its player's screen, {wizard.facingDirection} here; turned");
                WizardFacing.Turn(wizard, CopyFacing.PictureOf(state), (FacingDirection)(looks - 1));
                wizard.isFacingRight = wizard.facingDirection != FacingDirection.Left;
            }
        }

        /// <summary>The own wizard, for its press (InputState.Faces).</summary>
        internal static byte Says(Player? own) => own == null || own.facingDirection > FacingDirection.Left ? (byte)0 : (byte)(1 + (int)own.facingDirection);

        private static PressLook.OwnCast _ownCast;

        private static byte _ownNear;
        private static int _nearFrame = -1;

        private static void OnSessionEnd()
        {
            _ownCast = default(PressLook.OwnCast);
            _ownNear = 0;
            _nearFrame = -1;
            _onlyShows = false;
            System.Array.Clear(_stands, 0, _stands.Length);
            System.Array.Clear(_hosts, 0, _hosts.Length);
#if DEBUG
            MissedAim = Vector2.zero;
            WalksInstead = Vector2.zero;
#endif
        }

        /// <summary>The own wizard begins a cast, and has not asked for its way yet.</summary>
        internal static void OwnBegins(Player own)
        {
            _ownCast.Begins(Says(own), Time.frameCount);
            if (Camera.main == null || own.attackOriginTrans == null || own.inputDevice == null) return;
            _ownNear = PointerNear.Of(own.inputDevice.GetMouseDist);
            _nearFrame = Time.frameCount;
        }

        /// <summary>How close the pointer was as the own wizard's cast of this frame began; without one, as close as it is now.</summary>
        internal static byte NearAtPress(float now) => _nearFrame == Time.frameCount ? _ownNear : PointerNear.Of(now);

        /// <summary>For a cast of the own wizard that comes from a button that was still down, beside its name (PressLook.OfTheCast).</summary>
        internal static byte SaysOfCast(Player own) =>
            (byte)(NearAtPress(InputState.MostDistance) | (own.inputDevice != null && own.inputDevice.GetAimVector() == Vector2.zero ? PressLook.AtRest : 0));

        /// <summary>The own wizard, for a press of this frame: before anything that has struck it since its cast.</summary>
        internal static byte SaysAtPress(Player own) => _ownCast.AtPress(Time.frameCount, Says(own));

        // Thunder Drop, Chaos Drop, Earth Jump and Lightning Sword ask for the aim itself (__2: false) and stay on the spot without one. A press says where its wizard looks
        // instead of no aim, for all the others. So these four leapt 4.5 to 5.5 units that way on every screen but their player's, and on the host's too.
        // A cast from a button that was still down says it beside its name. Until combined-905 the newest aim counted for it: let go of at once, the host's wizard stayed on the spot and the
        // guest was pulled back 5.5 units (swing-turn-versus 2026-12-30_11-20-42, 146.8 s).
        private static void DidNotAim(Player __instance, bool __1, bool __2, ref Vector2 __result)
        {
            int slot = __instance.playerID;
            if (!__1 || __2 || !NetManager.SessionActive || slot < 0 || slot >= NetManager.MaxSlots) return;
            if (slot != InputCapture.LocalSlot && NetManager.CastTold(slot, out var way, out byte said))
            {
                var aim = PressLook.BareAimOf(said, __result == Vector2.zero);
                if (aim != PressLook.BareAim.Here) __result = aim == PressLook.BareAim.Told ? way : Vector2.zero;
            }
            else if (slot == InputCapture.LocalSlot ? OwnActionPrediction.RepeatsWithoutAim : NetManager.DidNotAim(slot)) __result = Vector2.zero;
        }

        // A basic arcana asks for the bare aim as well, whether it steps forward (all but Flame Punch, which always does). Without an aim its player's own wizard stands, and the way that it
        // looks, told instead, made all the others step up to 1.8 units; then the own one was led there (refused-counts, four of four on 2026-12-30, O601).
        private static void DidNotStep(Player.MeleeAttackState __instance, ref bool __result)
        {
            int slot = __instance.parent != null ? __instance.parent.playerID : -1;
            if (!__result || !StepsByAim(__instance) || !NetManager.SessionActive || slot < 0 || slot >= NetManager.MaxSlots) return;
            bool none = slot == InputCapture.LocalSlot ? OwnActionPrediction.RepeatsWithoutAim
                : NetManager.CastTold(slot, out _, out byte said) ? PressLook.IsAtRest(said) : NetManager.DidNotAim(slot);
            if (!none) return;
            __instance.movementApplied = __result = false;
            __instance.movementVector = Vector2.zero;
        }

        /// <summary>It steps forward only if there is an aim. With Lock Aim (and no mouse) it goes by the stick for walking, and that the copies know as it is.</summary>
        internal static bool StepsByAim(Player.MeleeAttackState strike) =>
            !strike.forceMovement && !(ChaosInputDevice.lockControllerAim && strike.parent.inputDevice != null && !strike.parent.inputDevice.IsMouseAim);

        // __1: the aim is asked for, not the stick for walking. __2: at rest, where it looks.
        private static void LooksWhereItsPlayerDid(Player __instance, bool __1, bool __2)
        {
            int slot = __instance.playerID;
            if (__1 && _onlyShows || !__2 || !NetManager.SessionActive || slot == InputCapture.LocalSlot || slot < 0 || slot >= NetManager.MaxSlots) return;
            byte faces = NetManager.FacesOf(slot);
            if (!PressLook.Counts(faces) || __instance.inputDevice == null || (__1 ? __instance.inputDevice.GetAimVector() : __instance.inputDevice.GetMoveVector()) != Vector2.zero) return;
            var way = (FacingDirection)(faces - 1);
            if (__instance.facingDirection == way) return;
            // A copy that is a tenth of a second behind is still in its Whirlwind as its player has cast the next arcana, and that turned the own wizard. The whirl went back that way, 1.7 units
            // (moments-random 2026-12-30_20-39-04, 134.1 s). The look of a later cast is not for this one: it goes on as it went.
            if (CastHands.IsBehindItsPlayer(slot)) return;
            ThrottledLog.Info("press-facing", $"[InputRelay] the wizard in slot {slot} looks {way} as the game asks for its way on its player's screen, {__instance.facingDirection} here");
            __instance.facingDirection = way;
            __instance.isFacingRight = way != FacingDirection.Left; // as Entity.FaceTarget
        }
    }
}
