using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // A held basic arcana swings again and again, and each swing goes where the player aims as it begins. That moment is 5 to 100 ms
    // later on the other screens. In versus-match 2026-12-27_22-10-06, 175.5 s, a guest saw the lightning at the end of its combo on the
    // right, and it hurt on the left. Now the player's own screen names each swing and its direction (InputState.Shot, ToldSwings), and
    // the others turn theirs before it strikes. A swing that is about to strike before the word is here waits a moment for it (SwingPatience): the player's screen had stood still
    // for a tenth of a second, its copies were a swing ahead and struck where it had aimed one swing before (versus-match-air 2026-12-29_20-36-03, 74.5 s). Nothing else waits.
    // The same for every other arcana: one that begins without a press, because its button is still down, takes the aim of that moment too, and
    // a dash the stick. A dash pressed too early in a cast does so each time: it goes off when the cast lets it. The second Shock Dragon of a held button flew off to the left on
    // its player's screen and upwards on the others, near a diagonal (moments-random 2026-12-28_12-35-13, 89.3 s).
    [ModFeature]
    internal static class SwingWays
    {
        private const float SameWay = 0.9994f; // cosine of 2 degrees

        private struct Swing
        {
            public Player.MeleeAttackState? State;
            public ulong Name;
            public ulong Before; // the name of the swing before it, if both are of one press, else 0
            public bool Struck, Settled;
            public int Frame; // in which it began
        }
        private static readonly Swing[] _swings = new Swing[NetManager.MaxSlots];
        private static readonly SwingCount[] _counts = new SwingCount[NetManager.MaxSlots];
        private static readonly SwingPatience[] _patience = new SwingPatience[NetManager.MaxSlots];
        private static Player.SkillState? _begins;       // it is about to ask for the aim
        private static ulong _name;                       // of that one, 0 = not named yet

#if DEBUG
        internal static int Turned, Waited; // for swing-turn
        internal static Action<int, Vector2>? OnStrike = null; // slot, direction
#endif

        private static readonly AccessTools.FieldRef<Player.EarthSpikeBasic, FacingDirection> SpikeDirection = AccessTools.FieldRefAccess<Player.EarthSpikeBasic, FacingDirection>("curFacingDir");
        private static readonly AccessTools.FieldRef<Player.EarthSpikeBasic, SortSpriteLayer> SpikeSorter = AccessTools.FieldRefAccess<Player.EarthSpikeBasic, SortSpriteLayer>("spriteSorter");
        private static readonly AccessTools.FieldRef<Player.UseIceChargeSwordBasic, IceChargeSword> FirstSword =
            AccessTools.FieldRefAccess<Player.UseIceChargeSwordBasic, IceChargeSword>("firstSword");
        private static readonly AccessTools.FieldRef<Player.UseIceChargeSwordBasic, IceChargeSword> SecondSword =
            AccessTools.FieldRefAccess<Player.UseIceChargeSwordBasic, IceChargeSword>("secondSword");

        private static readonly AccessTools.FieldRef<Player, bool> NextHand = AccessTools.FieldRefAccess<Player, bool>("playForehandAnim");
        private static readonly AccessTools.FieldRef<Player, bool> LastHand = AccessTools.FieldRefAccess<Player, bool>("forehandAnimPlayed");

        private static IEnumerable<Action> PatchParts(Harmony h)
        {
            foreach (var one in BeginThemselves)
                yield return () => h.Patch(AccessTools.DeclaredMethod(one, "OnEnter"), prefix: new HarmonyMethod(typeof(SwingWays), nameof(CastBegins)), postfix: new HarmonyMethod(typeof(SwingWays), nameof(BegunByItself)));
        }

        private static void Patch(Harmony h)
        {
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(SwingWays), name);
            var swing = typeof(Player.MeleeAttackState);
            h.Patch(AccessTools.DeclaredMethod(swing, "OnEnter"), prefix: Own(nameof(Begins)), postfix: Own(nameof(Begun)));
            h.Patch(AccessTools.DeclaredMethod(swing, "HandleComboCount"), postfix: Own(nameof(Strikes)));
            h.Patch(AccessTools.DeclaredMethod(swing, "Update"), prefix: Own(nameof(BeforeStrike)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.NegMeleeState), "Update"), prefix: Own(nameof(BeforeStrike)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.SkillState), "OnEnter"), prefix: Own(nameof(CastBegins)), postfix: Own(nameof(CastBegun)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.BaseDashState), "OnEnter"), prefix: Own(nameof(CastBegins)), postfix: Own(nameof(CastBegun)));
        }

        private static void Init(BepInEx.Configuration.ConfigFile cfg) => Pump.Add(113, "ways of casts", SettleCasts); // after "remote input"

        private static void OnSessionEnd()
        {
            Array.Clear(_swings, 0, _swings.Length);
            Array.Clear(_casts, 0, _casts.Length);
            Array.Clear(_counts, 0, _counts.Length);
            Array.Clear(_patience, 0, _patience.Length);
            _begins = null;
        }

        // The wizard, or what it made, went with its floor, and nobody asks for it again. Named here it would stay in memory with all that hangs on it.
        private static void ForgetGone()
        {
            for (int slot = 0; slot < _swings.Length; slot++)
            {
                if (_swings[slot].State is Player.MeleeAttackState swing && swing.parent == null) _swings[slot].State = null;
                if (_casts[slot].State is Player.SkillState cast && cast.parent == null) _casts[slot].State = null;
                if (_casts[slot].Began is Player.SkillState began && began.parent == null) _casts[slot].Began = null;
            }
            if (_begins != null && _begins.parent == null) _begins = null;
        }

        private static int SlotOf(Player.SkillState state)
        {
            int slot = state.parent != null ? state.parent.playerID : -1;
            return NetManager.SessionActive && slot >= 0 && slot < _swings.Length ? slot : -1;
        }

        private static void Begins(Player.MeleeAttackState __instance)
        {
            _begins = __instance.isBasic && SlotOf(__instance) >= 0 ? __instance : null;
            _name = 0;
        }

        // Not before the cast has got its number, which happens inside OnEnter.
        private static ulong NameNow(int slot)
        {
            if (_name == 0)
            {
                int skill = Array.IndexOf(_begins!.parent.assignedSkills, _begins);
                _name = _counts[slot].Next(AttackDice.LastCast(slot, skill).Press, WizardHitSync.LastBlow(slot));
            }
            return _name;
        }

        /// <summary>A cast of this wizard is in its first call at this moment, and may ask for its way.</summary>
        internal static bool IsBeginning(int slot) => _begins != null && SlotOf(_begins) == slot;

        /// <summary>The swing of this wizard that takes its aim at this moment, 0 = none.</summary>
        internal static ulong Aiming(int slot) => _begins != null && SlotOf(_begins) == slot ? NameNow(slot) : 0UL;

        /// <summary>The dash of this wizard that takes the stick at this moment, 0 = none. Not before it has its number: what a relic asks
        /// before that is not for the dash.</summary>
        internal static ulong AimingDash(int slot) =>
            _begins is Player.BaseDashState && SlotOf(_begins) == slot && CastHands.HasNumber(slot, _begins) ? NameNow(slot) : 0UL;

        /// <summary>The button of the arcana that this wizard begins at this moment, if it is the first cast of its press, else -1. Not before the cast has its number.</summary>
        internal static int FirstOfPress(int slot)
        {
            if (_begins == null || SlotOf(_begins) != slot || !CastHands.HasNumber(slot, _begins)) return -1;
            int skill = Array.IndexOf(_begins.parent.assignedSkills, _begins);
            return skill >= 0 && skill < InputState.Skills && AttackDice.LastCast(slot, skill).Number == 1 ? skill : -1;
        }

        /// <summary>
        /// The cast of this wizard that asks how close the pointer is: its name, and its button if it is the first of its press, else -1. Lightning Sword asks after what all casts
        /// do as they begin, when nothing takes its aim any more.
        /// </summary>
        internal static ulong Pointing(int slot, out int first)
        {
            first = FirstOfPress(slot);
            if (_begins != null) return Aiming(slot);
            var last = _casts[slot];
            if (last.Frame != Time.frameCount || last.Began is not Player.SkillState cast || cast.parent == null || !ReferenceEquals(cast.parent.fsm.currentState, cast)) return 0;
            int skill = Array.IndexOf(cast.parent.assignedSkills, cast);
            if (skill >= 0 && skill < InputState.Skills && AttackDice.LastCast(slot, skill).Number == 1) first = skill;
            return last.Name;
        }

        private static void Begun(Player.MeleeAttackState __instance)
        {
            if (!ReferenceEquals(_begins, __instance)) return;
            int slot = SlotOf(__instance);
            ulong name = NameNow(slot);
            _swings[slot] = new Swing { State = __instance, Name = name, Before = FirstOfPress(slot) >= 0 ? 0UL : _swings[slot].Name, Frame = Time.frameCount };
            _begins = null; // not before FirstOfPress
            _patience[slot].Begins();
            if (slot != NetManager.OwnSlot) return;
            CopyFacing.ToTell(__instance.inputVector.x, __instance.inputVector.y, (int)__instance.parent.facingDirection, out float x, out float y);
            VolleyShots.TellSwing(name, new Vector2(x, y), PressFacing.SaysOfCast(__instance.parent));
        }

        // ---- arcana that are no swings ----

        private struct Cast
        {
            public Player.SkillState? State; // null: nothing is left to do for it
            public ulong Name;
            public Player.SkillState? Began; // it stays, State does not
            public int Frame;
        }
        private static readonly Cast[] _casts = new Cast[NetManager.MaxSlots];

        // These ask for their aim in an OnEnter of their own and never come to SkillState.OnEnter, so nobody was told their way. A Flame Swirl whose button was held through a slide went
        // to the left on its player's screen and to the right on all others, 6.4 units apart (moments-random-fight 2026-12-29_18-57-21 and 19-04-59, 270 s).
        // tools/PatchCheck/Beginning.cs finds one that is missing here.
        internal static readonly Type[] BeginThemselves =
        {
            typeof(Player.BaseJumpState), typeof(Player.SummonDecoyDash), typeof(Player.TeleStrikeState), typeof(Player.UseBlazingBlitz), typeof(Player.UseChaosDrop),
            typeof(Player.UseFlameSwirl), typeof(Player.UseFlameWolf), typeof(Player.UseHeroicLeap), typeof(Player.UseMortalCoil), typeof(Player.UseShatterStone),
            typeof(Player.UseThrowBoulder), typeof(Player.UseThunderDrop), typeof(Player.UseTornadoKick), typeof(Player.UseVineJump), typeof(Player.UseWhirlwind), typeof(Player.UseWindSlam),
            typeof(Player.UseEarthRebound), typeof(Player.UseFlamePunch),
        };

        // They are on their way as soon as they have asked: a word that comes later turns none of them.
        private static void BegunByItself(Player.SkillState __instance)
        {
            if (!ReferenceEquals(_begins, __instance)) return;
            CastBegun(__instance);
            int slot = SlotOf(__instance);
            if (slot >= 0) _casts[slot].State = null;
        }

        // The basic arcana do not come through here.
        private static void CastBegins(Player.SkillState __instance)
        {
            int slot = SlotOf(__instance);
            _begins = slot >= 0 ? __instance : null;
            _name = 0;
            if (slot >= 0 && slot == NetManager.OwnSlot) VolleyShots.CastBegins();
        }

        private static void CastBegun(Player.SkillState __instance)
        {
            if (!ReferenceEquals(_begins, __instance)) return;
            int slot = SlotOf(__instance);
            ulong name = NameNow(slot);
            _begins = null;
            _casts[slot] = new Cast { State = __instance, Name = name, Began = __instance, Frame = Time.frameCount };
            if (slot != NetManager.OwnSlot || SwingCount.WentWithItsPress(Array.IndexOf(__instance.parent.assignedSkills, __instance), PressedNow())) return;
            CopyFacing.ToTell(__instance.inputVector.x, __instance.inputVector.y, (int)__instance.parent.facingDirection, RolledItsWay(__instance), out float x, out float y);
            VolleyShots.TellSwing(name, new Vector2(x, y), PressFacing.SaysOfCast(__instance.parent));
        }

        // As their OnEnter does it: without an aim a rolled way, and no unit of it.
        private static readonly AccessTools.FieldRef<Player.BaseJumpState, float> JumpRange = AccessTools.FieldRefAccess<Player.BaseJumpState, float>("jumpRange");

        private static bool RolledItsWay(Player.SkillState cast) =>
            (cast is Player.UseThunderDrop || cast is Player.UseChaosDrop) && JumpRange((Player.BaseJumpState)cast) == 0f;

        // Own wizard: a press carries its aim itself. Told of such a cast as well, the others would no longer know the swing that the press cut short
        // for the newest one (CutCasts.Owes).
        private static int PressedNow()
        {
            int pressed = 0;
            for (int skill = 0; skill < InputState.Skills; skill++)
            {
                string button = InputCapture.GameplayActions[skill];
                if (InputCapture.AnyPlayerButtonDown(button) || OwnActionPrediction.RepeatsDown(button)) pressed |= 1 << skill;
            }
            return pressed;
        }

        private static void SettleCasts()
        {
            if (!NetManager.SessionActive) return;
            for (int slot = 0; slot < _casts.Length; slot++)
                if (slot != NetManager.OwnSlot && _casts[slot].State is Player.SkillState cast) SettleCast(slot, cast);
        }

        // Until then its way can change without a trace: these make and move nothing before they go off, the first shot of a volley takes the way that
        // the volley began with, and a dash reads its way in every step. Others could already be on their way.
        private static bool CanTurn(Player.SkillState cast) =>
            cast is Player.BaseDashState dash ? !dash.finishedDashing
            : cast is Player.ProjectileChainAttackState volley ? volley.firstAnim
            : !cast.skillExecuted && !cast.isHoldSkill && cast.allowRepeating;

        // The word came after it began.
        private static void SettleCast(int slot, Player.SkillState cast)
        {
            var wizard = cast.parent;
            if (wizard == null || wizard.fsm == null || !ReferenceEquals(wizard.fsm.currentState, cast) || !CanTurn(cast))
            {
                _casts[slot].State = null;
                return;
            }
            if (!NetManager.SwingTold(slot, _casts[slot].Name, out var way)) return;
            _casts[slot].State = null;
            var here = cast.inputVector;
            if (Vector2.Dot(here.normalized, way) >= SameWay && (int)wizard.facingDirection == CopyFacing.SideOf(way.x, way.y)) return;
            cast.inputVector = way * (here.magnitude > 0.01f ? here.magnitude : 1f);
            if (cast is Player.BaseDashState) wizard.movement.dashVector = cast.inputVector;
            var faced = wizard.facingDirection;
            wizard.FaceTarget((Vector2)wizard.transform.position + way, 4, false);
            if (wizard.facingDirection != faced) CastHands.ShowTurned(wizard, cast);
#if DEBUG
            Turned++;
#endif
            ThrottledLog.Info("cast-turned", $"[Sync] P{wizard.playerID}'s {cast.skillID} went another way on its player's own screen; turned here too.");
        }

        // The first thing that every basic arcana does as it strikes. The earth spikes also do it as they begin.
        private static void Strikes(Player.MeleeAttackState __instance)
        {
            int slot = SlotOf(__instance);
            if (slot < 0 || !ReferenceEquals(_swings[slot].State, __instance) || __instance is Player.EarthSpikeBasic && !__instance.attackExecuted) return;
#if DEBUG
            if (!_swings[slot].Struck) OnStrike?.Invoke(slot, __instance.inputVector);
#endif
            _swings[slot].Struck = true;
        }

        /// <summary>This cast has done its work: thrown, fired, struck. The darts and the air streak say so only when all of them are out.</summary>
        internal static bool HasActed(Player.SkillState cast)
        {
            if (!(cast is Player.MeleeAttackState swing)) return cast.skillExecuted;
            int slot = SlotOf(cast);
            return swing.attackExecuted || slot >= 0 && ReferenceEquals(_swings[slot].State, cast) && _swings[slot].Struck;
        }

        private static readonly AccessTools.FieldRef<Player.UseTornadoKick, bool> WhirlIsMade = AccessTools.FieldRefAccess<Player.UseTornadoKick, bool>("tornadoCreated");

        /// <summary>What the host says of a cast that was cut: it had made what it makes. As HasActed, but a Tornado Kick says there that it is done as it begins, and makes its whirl in the
        /// next frame. The host's wizard died in between, and every guest had a whirl (moments-1 2026-12-31_02-48-05, leap.strike-1.death.guest).</summary>
        internal static bool HasWorked(Player.SkillState cast) => cast is Player.UseTornadoKick kick ? WhirlIsMade(kick) : HasActed(cast);

        /// <summary>The player's own screen has not named a later swing than this one.</summary>
        internal static bool IsNewest(int slot, Player.MeleeAttackState swing) =>
            ReferenceEquals(_swings[slot].State, swing) && NetManager.IsNewestSwing(slot, _swings[slot].Name);

        private static bool BeforeStrike(Player.MeleeAttackState __instance)
        {
            int slot = SlotOf(__instance);
            if (slot < 0) return true;
            Settle(slot, __instance);
            if (!AwaitsItsWay(slot, __instance))
            {
                if (slot != NetManager.OwnSlot && IsOverdue(slot, __instance)) StrikeNow(__instance);
                return true;
            }
            __instance.UpdateRepeatLock(string.Empty); // the game does this in every frame of a swing
            ThrottledLog.Info("swing-waits", $"[Sync] P{__instance.parent.playerID}'s {__instance.skillID} is ahead of its player's own screen; it waits for its way.");
            return false;
        }

        private static bool AwaitsItsWay(int slot, Player.MeleeAttackState swing)
        {
            var now = _swings[slot];
            if (slot == NetManager.OwnSlot || now.Name == 0 || now.Settled || now.Struck || !ReferenceEquals(now.State, swing) || swing.attackExecuted
                || swing.parent.anim.GetCurrentAnimatorStateInfo(0).normalizedTime < swing.animExecTime && !IsOverdue(slot, swing)) return false; // overdue: it too would strike in this frame
            bool first = _patience[slot].IsNew;
            if (!_patience[slot].Waits(Time.time, NetManager.IsSilent(slot), NetManager.IsNewestSwing(slot, now.Before))) return false;
#if DEBUG
            if (first) Waited++;
#endif
            return true;
        }

        // The host's game had stood still for 0.2 s, and the ice swords of a guest should have struck in that time. The next blow of an enemy came before them, and what
        // the guest had seen them do was for nothing (playthrough-earth 2026-12-29_20-50-34, 909.0 s). In the frame in which it began the animator still has the picture before.
        private static bool IsOverdue(int slot, Player.MeleeAttackState swing)
        {
            var now = _swings[slot];
            if (!ReferenceEquals(now.State, swing) || now.Struck || swing.attackExecuted || Time.frameCount == now.Frame
                || swing is Player.NegMeleeState charging && !charging.useBaseMAS && !charging.holdReleased) return false;
            var anim = swing.parent.anim;
            var picture = anim.GetCurrentAnimatorStateInfo(0);
            return ChargeRule.IsOverdue(picture.normalizedTime, swing.animExecTime, picture.length, anim.speed, Time.deltaTime);
        }

        /// <summary>The name of this swing of this wizard, 0 = nobody can tell which one it is.</summary>
        internal static ulong NameOf(int slot, Player.MeleeAttackState swing) => ReferenceEquals(_swings[slot].State, swing) ? _swings[slot].Name : 0UL;

        private static void Settle(int slot, Player.MeleeAttackState swing)
        {
            var now = _swings[slot];
            if (slot == NetManager.OwnSlot || now.Settled || now.Struck || !ReferenceEquals(now.State, swing) || swing.attackExecuted
                || !NetManager.SwingTold(slot, now.Name, out var way, out byte said)) return;
            _swings[slot].Settled = true;
            _patience[slot].Told();
            // Near a diagonal less than that already shows another side of the wizard (versus-duel-4p 2026-12-28_02-25-32, 59.1 s).
            var here = swing.inputVector;
            if (Vector2.Dot(here.normalized, way) < SameWay || (int)swing.parent.facingDirection != CopyFacing.SideOf(way.x, way.y)) Turn(swing, way);
            if (PressLook.IsAtRest(said) && swing.movementApplied && PressFacing.StepsByAim(swing)) EndStep(swing);
        }

        // It began before the word, and its player gave no aim: that one stands (PressFacing.DidNotStep).
        private static void EndStep(Player.MeleeAttackState swing)
        {
            swing.movementApplied = false;
            swing.movementVector = Vector2.zero;
            swing.parent.movement.EndMovement();
        }

        /// <summary>Strikes at once: the host's did, before a blow ended it.</summary>
        internal static void StrikeNow(Player.MeleeAttackState swing)
        {
            int slot = SlotOf(swing);
            if (slot >= 0) Settle(slot, swing);
            swing.attackExecuted = true; // as the game, which lets the darts take it back
            swing.ExecuteAttack();
        }

        private static void Turn(Player.MeleeAttackState swing, Vector2 way)
        {
            var wizard = swing.parent;
            Vector2 before = swing.inputVector, after = way * (before.magnitude > 0.01f ? before.magnitude : 1f);
            swing.inputVector = after;
            // With the aim locked the wizard steps where it walks, not where it strikes.
            var movement = wizard.movement;
            if (swing.movementApplied && (swing.movementVector - before).sqrMagnitude < 0.0001f)
            {
                swing.movementVector = after;
                if ((movement.moveVector - before).sqrMagnitude < 0.0001f)
                {
                    movement.moveVector = after;
                    if (wizard.rigidbody2D.velocity.sqrMagnitude > 0.01f) movement.MoveToMoveVector(0f, false);
                }
            }
            var faced = wizard.facingDirection;
            bool facedRight = wizard.isFacingRight;
            wizard.FaceTarget((Vector2)wizard.transform.position + after, 4, false);
            if (wizard.facingDirection != faced) PlayOn(swing);
            TurnWhatItHolds(swing, after, wizard.isFacingRight != facedRight);
#if DEBUG
            Turned++;
#endif
            ThrottledLog.Info("swing-turned", $"[Sync] P{wizard.playerID}'s {swing.skillID} went another way on its player's own screen; turned here too.");
        }

        // The same stroke with the same hand, seen from the other side, and as far as it was.
        // One that waited for its way is past the strike, and strikes at once.
        private static void PlayOn(Player.MeleeAttackState swing) =>
            PlayAgain(swing, Mathf.Min(swing.parent.anim.GetCurrentAnimatorStateInfo(0).normalizedTime, 0.99f * swing.animExecTime));

        /// <summary>The stroke that this wizard makes, once more from there, with the hand that LastHand says.</summary>
        internal static void PlayAgain(Player.MeleeAttackState swing, float shown)
        {
            var wizard = swing.parent;
            float start = swing.animStartTime;
            if (shown > start && shown < swing.animExecTime) swing.animStartTime = shown;
            NextHand(wizard) = LastHand(wizard);
            try { swing.PlayAnimation(swing.comboCounter); }
            finally { swing.animStartTime = start; }
        }

        // These three are made as the swing begins, each turned in the way in which its arcana does it.
        private static void TurnWhatItHolds(Player.MeleeAttackState swing, Vector2 way, bool otherSide)
        {
            var held = swing.currentAttackObject;
            if (swing is Player.EarthSpikeBasic spike && held != null)
            {
                NewDirection(spike, way);
                Vector2 seen = way;
                if (!swing.parent.isFacingRight && swing.setParent) seen.x = -seen.x;
                held.transform.localEulerAngles = Globals.GetRotationVector(seen);
                Aim(held, way);
            }
            else if (swing is Player.UseEarthAxeBasic && held != null)
            {
                held.transform.localEulerAngles = Globals.GetRotationVector(way);
                Aim(held, way);
            }
            else if (swing is Player.UseIceChargeSwordBasic swords)
            {
                Vector2 seen = way;
                if (otherSide) seen.x = -seen.x;
                foreach (var sword in new[] { FirstSword(swords), SecondSword(swords) })
                {
                    if (sword == null) continue;
                    sword.transform.rotation = Globals.GetRotationQuaternion(seen);
                    Aim(sword, way);
                }
            }
        }

        // It asks for its direction once, as it begins, and strikes by that: only to the right or left with the spike's own picture and a burst of rock. One that had begun downwards and was turned
        // to the right struck without both (refused-counts-versus 2026-12-30_20-39-47, 31.1 s, on a guest; 21-16-28, 20.9 s, on the host).
        private static void NewDirection(Player.EarthSpikeBasic spike, Vector2 way)
        {
            var direction = Globals.GetPrimaryDirection(way, false, false);
            SpikeDirection(spike) = direction;
            if (LastHand(spike.parent) && SpikeSorter(spike) is SortSpriteLayer sorter) sorter.yValueOffset = direction == FacingDirection.Up ? 0f : -1.5f; // as its OnEnter
        }

        private static void Aim(MeleeAttackObject held, Vector2 way)
        {
            held.attackVec = way;
            if (held.attack != null) held.attack.knockbackOverwriteVector = way;
        }
    }
}
