using System;
using Chaos.AnimatorExtensions;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // A press in the middle of a cast does nothing at first. If the button is still down when that cast can be cut short, the game begins the arcana then,
    // with the aim and the stick of that moment. Another player's wizard reaches that moment here some milliseconds sooner or later than on its player's own
    // screen, and the player may have let go in between: then it cast here alone, on the host with all that follows (moments-random 2026-12-28_13-44-49, 193.5 s:
    // a meteor signature that no guest saw). So it waits for its player's word that the cast has begun there (InputState.Hand).
    [ModFeature]
    internal static class HeldCasts
    {
        private static readonly HeldCast[,] _casts = new HeldCast[NetManager.MaxSlots, InputState.Skills];
#if DEBUG
        internal static int Kept; // presses that waited, for tap-edge
        internal static int MadeUp; // casts that met the end of the same arcana
#endif

        private static readonly HeldCast[] _afterParry = new HeldCast[NetManager.MaxSlots];

        private static void Patch(HarmonyLib.Harmony h)
        {
            h.Patch(HarmonyLib.AccessTools.DeclaredMethod(typeof(Player.ParryState), nameof(Player.ParryState.OnEnter)), prefix: new HarmonyLib.HarmonyMethod(typeof(HeldCasts), nameof(ParryBegins)));
            h.Patch(HarmonyLib.AccessTools.DeclaredMethod(typeof(Player.ParryState), nameof(Player.ParryState.FixedUpdate)), prefix: new HarmonyLib.HarmonyMethod(typeof(HeldCasts), nameof(ParryMayEnd)));
        }

        private static void ParryBegins(Player ___parent)
        {
            if (___parent.playerID >= 0 && ___parent.playerID < _afterParry.Length) _afterParry[___parent.playerID] = default(HeldCast);
        }

        // The game goes on from a parry with the first arcana whose button is down; out of a stun, a fall or a menu it asks for a new press. A parry is over here a round trip sooner than
        // for its player, who may let go until then: their wizard then stood, and the one here swung once more, with damage. So it stays in the parry until its player's
        // has begun that cast, or the button is up here too.
        private static bool ParryMayEnd(Player ___parent, ChaosQuickStopwatch ___parryStopwatch)
        {
            int slot = ___parent.playerID;
            if (___parryStopwatch.IsRunning || !NetManager.SessionActive || slot == NetManager.OwnSlot || slot < 0 || slot >= _afterParry.Length) return true;
            for (int skill = 0; skill < InputState.Skills; skill++)
            {
                if (!NetManager.RemoteInputs[slot].HeldButtons.Contains(InputCapture.GameplayActions[skill]) || PlayerStateSync.ArcanaAt(___parent, skill)?.IsReady() != true) continue;
                _afterParry[slot].Waits(NetManager.LastPress(slot, skill), CastHands.NextIsTold(slot, skill), Time.unscaledTime, out bool waits);
                return !waits;
            }
            return true;
        }

        private static void Init(BepInEx.Configuration.ConfigFile cfg) => Pump.Add(114, "casts from held buttons", MakeUp); // after "remote input"

        private static readonly OwedCast[,] _owed = new OwedCast[NetManager.MaxSlots, InputState.Skills];

        private static void OnSessionEnd()
        {
            Array.Clear(_casts, 0, _casts.Length);
            Array.Clear(_owed, 0, _owed.Length);
            Array.Clear(_afterParry, 0, _afterParry.Length);
            Array.Clear(_heldInStun, 0, _heldInStun.Length);
        }

        private static Player? WizardOf(int slot)
        {
            var wizards = GameController.playerScripts;
            return wizards != null && slot >= 0 && slot < wizards.Length ? wizards[slot] : null;
        }

        // Its press could begin a cast here, and began nothing at once on its player's own screen. Or it has cast already and could again out of another arcana: the button stayed down through that one,
        // or the old arcana was swapped for this one. Asked for the first cast alone, a copy cast the arcana that was swapped in while its player, who had let go just before the storm could be cut
        // short, cast nothing more (moments-1 2026-12-31_05-45-29, 245.7 s, on both guests; 2026-12-30_00-21-38).
        private static bool IsOpen(Player wizard, int slot, int skill)
        {
            var arcana = skill < wizard.assignedSkills.Length ? wizard.assignedSkills[skill] : null;
            if (arcana == null || wizard.IsDead || NetManager.PressLeftOut(slot, skill)) return false;
            int made = AttackDice.CastsSincePress(slot, skill);
            bool inItself = ReferenceEquals(wizard.fsm.currentState, arcana);
            return (made > 0 ? OwedCast.CanBeOwed(made, skill == 0, inItself) : NetManager.NothingYet(slot, skill) && (!inItself || MayFollow(wizard, arcana))) && arcana.IsReady();
        }

        // One swing of a basic arcana after another, each with a tap of its own. With the relic for quicker swings a tap ended just before the swing could be followed: its
        // player's wizard swung 24 times, and its copy, there some milliseconds sooner, 25 (relic-kinds-1 2026-12-28_23-45-28, 31.2 and 44.9 s). Such a swing cannot be taken back
        // well: out of standing the game counts the combo anew. Before that moment nothing waits, for the game asks for this button in every frame and the time would run out.
        private static bool MayFollow(Player wizard, Player.SkillState arcana) =>
            arcana is Player.MeleeAttackState swing && swing.isBasic && swing.attackExecuted && AnimationExtension.GetAnimTime(wizard.anim) >= swing.cancelThreshold;

        // Its copy can stand already, and any press begins a swing then: a tap in the last 20 ms of the third swing (relic-kinds-1 2026-12-29_02-05-14, 146.7 s). The press says
        // whether it began something at once (IsOpen), so only one that did not waits. Other arcana have an answer of their own, OwnActionPrediction.MetAnotherCast.
        private static bool IsBasic(Player wizard, int skill) => skill < wizard.assignedSkills.Length && wizard.assignedSkills[skill] is Player.SkillState arcana && arcana.isBasic;

        /// <summary>
        /// The press of this button did nothing here (it was made while this game stood still, or before a pull), and everybody was told so. A wizard that was busy then
        /// found the button down as its cast ended, and cast all the same: on the host alone, with all that it struck, while its player had the cast taken back
        /// (moments-versus 2026-12-28_19-00-32, steps-signature.press.blow.then-refused.guest). So the button counts as up until its next press.
        /// </summary>
        internal static bool WasRefused(int slot, string button)
        {
            int skill = Array.IndexOf(InputCapture.GameplayActions, button);
            return skill >= 0 && skill < InputState.Skills && NetManager.SessionActive && NetManager.PressLeftOut(slot, skill);
        }

        /// <summary>
        /// Host: this wizard is stunned now. The presses with which it has begun nothing were for nothing, and everybody is told so (StunnedInput.StunBegins); none
        /// of them is made up for after the stun. Not the basic arcana, which is never taken back, nor a signature that can still begin out of the stun.
        /// </summary>
        internal static void StunBegins(Player wizard, StunnedInput news)
        {
            int slot = wizard.playerID;
            var signature = OwnActionPrediction.HasSignature(wizard) ? wizard.GetSignatureSkill() : null;
            int counts = 0, nothing = 0, letGo = 0; // bit n = button n
            _heldInStun[slot] = 0;
            for (int skill = 0; skill < InputState.Skills; skill++)
            {
                ushort press = _presses[skill] = NetManager.PressLeftOut(slot, skill) ? (ushort)0 : NetManager.LastPress(slot, skill);
                var arcana = skill < wizard.assignedSkills.Length ? wizard.assignedSkills[skill] : null;
                if (press == 0 || arcana == null) continue;
                if (!NetManager.IsButtonDown(slot, skill)) letGo |= 1 << skill;
                if (StunnedInput.SomethingComesOf(skill == 0, ReferenceEquals(arcana, signature), NetManager.IsButtonDown(slot, skill), AttackDice.CastsSincePress(slot, skill)))
                {
                    counts |= 1 << skill;
                    if (ReferenceEquals(arcana, signature) && AttackDice.CastsSincePress(slot, skill) == 0) _heldInStun[slot] = press;
                    continue;
                }
                nothing |= 1 << skill;
                if (_casts[slot, skill].Press == press) _casts[slot, skill].Done();
            }
            news.StunBegins(_presses, counts, nothing, letGo);
        }

        /// <summary>Host: the stun goes on, and a signature that could still begin out of it was let go (ice holds it back). Nothing comes of that press any more either.</summary>
        internal static void StunGoesOn(Player wizard, StunnedInput news)
        {
            int slot = wizard.playerID;
            var signature = _heldInStun[slot] != 0 ? wizard.GetSignatureSkill() : null;
            if (signature == null) return;
            int skill = signature.skillSlot;
            bool same = skill >= 0 && skill < InputState.Skills && NetManager.LastPress(slot, skill) == _heldInStun[slot] && AttackDice.CastsSincePress(slot, skill) == 0;
            if (same && NetManager.IsButtonDown(slot, skill)) return;
            if (same) news.BeganNothingHere(_heldInStun[slot], skill, true);
            _heldInStun[slot] = 0;
        }

        private static readonly ushort[] _heldInStun = new ushort[NetManager.MaxSlots]; // the signature's press whose button was down as the stun began, 0 = none
        private static readonly ushort[] _presses = new ushort[InputState.Skills]; // for StunBegins alone

        /// <summary>The button of another player's wizard, which is busy or asked for a basic arcana, counts as up for now. A stun has rules of its own (StunnedInput).</summary>
        internal static bool Waits(int slot, string button)
        {
            int skill = Array.IndexOf(InputCapture.GameplayActions, button);
            if (skill < 0 || skill >= InputState.Skills || !NetManager.SessionActive) return false;
            if (!NetManager.IsHost && slot != NetManager.OwnSlot && ToldSignature.Waits(NetManager.IsToSign(slot, skill), AttackDice.CastsSincePress(slot, skill), CastHands.NextIsTold(slot, skill))) return true;
            var wizard = WizardOf(slot);
            if (wizard == null || wizard.fsm == null || MeterHeal.Asks(wizard) || PlayerStateSync.IsFree(wizard) && !IsBasic(wizard, skill) || PlayerStateSync.IsStunned(wizard)
                || !NetManager.RemoteInputs[slot].HeldButtons.Contains(button) && !NetManager.RemoteInputs[slot].PressedButtons.Contains(button)
                || !IsOpen(wizard, slot, skill)) return false;
            bool first = _casts[slot, skill].Waits(NetManager.LastPress(slot, skill), CastHands.NextIsTold(slot, skill), OwnActionPrediction.PlayedNow, out bool waits, AttackDice.CastsSincePress(slot, skill));
#if DEBUG
            if (first) Kept++;
#endif
            return waits;
        }

        /// <summary>
        /// This arcana, held down, would have begun here and waits for that word. One that was pressed later comes after it: the host's slide was over 45 ms sooner than its
        /// player's, and it cast the later one first (moments-random 2026-12-28_22-25-18, 279.0 s: X Strike and Chaos Lunge in another order, 3.5 units apart).
        /// </summary>
        internal static bool IsWaiting(int slot, int skill, ushort press) => _casts[slot, skill].IsWaiting(press, OwnActionPrediction.PlayedNow);

        /// <summary>
        /// A cast from a held button has begun on its player's own screen, and this wizard, still in the cast before, has yet to begin it. The host's is on the way of that cast already.
        /// Any cast of that button counts, not only its first: a Chaos Lunge, an X Strike, and the lunge again with its button still down. After two long pictures the copy was led on by the
        /// host's lunge, began its own 2.4 units further on and went its whole way from there (moments-random 2026-12-31_03-45-31, 282.1 s). Not a basic arcana's: its next swing is always to come.
        /// </summary>
        internal static bool IsToCome(int slot)
        {
            for (int skill = 0; skill < InputState.Skills; skill++)
                if (!NetManager.PressLeftOut(slot, skill) && (AttackDice.CastsSincePress(slot, skill) == 0 ? NetManager.NothingYet(slot, skill) : skill != 0)
                    && CastHands.NextHasBegun(slot, skill, out _)) return true;
            return false;
        }

        /// <summary>
        /// The button counts as down though it may be up already: its player's own wizard has cut its cast short with it, out of an arcana that asks for that only between two of its
        /// steps. The copy can come to that place later, when the word that the button went up is here too: it made all its steps, and the dash came after them or never.
        /// Any other arcana asks for it from its cancelThreshold on. A wizard that stands takes no button that is only held, so the word that such a cast has begun says that it cut this one short.
        /// With one input lost, or three frames late, the copy played the whole rest of a cast instead and began the next one 0.37 s late (OrdersTests.AButtonLetGoAsItCutsACast).
        /// </summary>
        internal static bool StaysDown(int slot, string button)
        {
            int skill = Array.IndexOf(InputCapture.GameplayActions, button);
            if (skill < 0 || skill >= InputState.Skills || !NetManager.SessionActive || slot == NetManager.OwnSlot) return false;
            var wizard = WizardOf(slot);
            return wizard != null && wizard.fsm != null && wizard.fsm.currentState is Player.SkillState cast && CutsShort(wizard, slot, skill, cast)
                && CastHands.NextHasBegun(slot, skill, out byte cut)
                && (!StepShots.WorksInSteps(cast) || CutWord.IsOf(cut, PlayerStateSync.SlotOf(wizard, cast)));
        }

        // The next cast of this button can only be one out of another arcana, from the button that is held: its press began nothing at once there, or it has cast already.
        // Not a basic one that has: its next swing is always to come.
        private static bool CutsShort(Player wizard, int slot, int skill, Player.SkillState cast)
        {
            var arcana = PlayerStateSync.ArcanaAt(wizard, skill);
            return arcana != null && !ReferenceEquals(arcana, cast) && !wizard.IsDead && !NetManager.PressLeftOut(slot, skill)
                && (AttackDice.CastsSincePress(slot, skill) > 0 ? skill != 0 : NetManager.NothingYet(slot, skill)) && arcana.IsReady();
        }

        // The copy was in the last swing of its combo a little longer than the player's own wizard, which stood and began the next one with a new press
        // (relic-kinds-1 2026-12-29_02-26-04, 96.8 s: the guest swung and struck, the host's copy of it did not). So with every arcana that cannot follow itself.
        // And with one that was held through another cast until its cooldown was over: here it lasted a frame longer, and the wizard walked by then
        // (OrdersTests.ACooldownThatEndsInTheTail). The word that it was cast can come after the wizard stands, so only the press waits for it.
        // Any cast of that button, not only its first: a Chaos Lunge, a Fireball, and the lunge again with its button still down. After a picture of 0.25 s the Fireball was past its end here, the
        // wizard stood without having asked for a button, and that lunge was never seen (no-aim 2026-12-31_04-26-12, 18.8 s, three times of three).
        private static void MakeUpAfterCast(int slot, int skill)
        {
            var wizard = WizardOf(slot);
            if (wizard == null || wizard.fsm == null)
            {
                _owed[slot, skill].Over();
                return;
            }
            var arcana = skill < wizard.assignedSkills.Length ? wizard.assignedSkills[skill] : null;
            ushort press = NetManager.LastPress(slot, skill);
            int made = AttackDice.CastsSincePress(slot, skill);
            if (arcana == null || press == 0 || wizard.IsDead || WizardHitSync.Reacting(wizard) || NetManager.PressLeftOut(slot, skill) || NetManager.IsSignaturePress(slot, skill)
                || !OwedCast.CanBeOwed(made, skill == 0, ReferenceEquals(wizard.fsm.currentState, arcana))) _owed[slot, skill].Over();
            // Of two buttons at once the game takes one, and the other did nothing on its player's screen either: with another arcana the press has to say so.
            else if (ReferenceEquals(wizard.fsm.currentState, arcana) || wizard.fsm.currentState is Player.SkillState && (made > 0 || NetManager.NothingYet(slot, skill))) _owed[slot, skill].Meets(press, OwnActionPrediction.PlayedNow);
            else if (PlayerStateSync.IsFree(wizard) && string.IsNullOrEmpty(wizard.fsm.queuedState) && arcana.IsReady()
                && (made > 0 ? CastHands.NextHasBegun(slot, skill, out _) : !NetManager.NothingYet(slot, skill) || CastHands.NextIsTold(slot, skill)) && _owed[slot, skill].Comes(press, OwnActionPrediction.PlayedNow))
            {
                NetManager.RepeatPress(slot, skill);
#if DEBUG
                MadeUp++;
#endif
            }
        }

        // The cast before it ended while it waited, and a wizard that stands does not ask for held buttons. Or its button is up already.
        private static void MakeUp()
        {
            if (!NetManager.SessionActive) return;
            for (int slot = 0; slot < NetManager.MaxSlots; slot++)
            {
                if (slot == NetManager.OwnSlot) continue;
                for (int skill = 0; skill < InputState.Skills; skill++)
                {
                    MakeUpAfterCast(slot, skill);
                    if (!_casts[slot, skill].IsOpen(OwnActionPrediction.PlayedNow)) continue;
                    var wizard = WizardOf(slot);
                    if (wizard == null || wizard.fsm == null || !PlayerStateSync.CanBegin(wizard, PlayerStateSync.ArcanaAt(wizard, skill)) || NetManager.LastPress(slot, skill) != _casts[slot, skill].Press
                        || !IsOpen(wizard, slot, skill) || !CastHands.NextIsTold(slot, skill)) continue;
                    _casts[slot, skill].Done();
                    NetManager.RepeatPress(slot, skill);
                }
            }
        }
    }
}
