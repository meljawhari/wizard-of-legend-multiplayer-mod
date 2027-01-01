using System;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // A wizard strikes forehand and backhand in turn, over all its arcana, and the game keeps only one flag for that. A copy that
    // made one stroke more or fewer than the player's own wizard (a volley cut short, a swing after a blow) then struck with the other
    // hand until something set the flag: in playthrough-air and -earth of 2026-12-28 with one Wind Slash in two and one Fire Arc in six.
    // It is not only a picture: a Fire Arc bends to the side of that hand, so it flew another way than its player saw.
    // Now the player's own screen names each cast and says how the flag stood (InputState.Hand), and the others begin theirs so.
    [ModFeature]
    internal static class CastHands
    {
        private struct Cast
        {
            public Player.SkillState? State;
            public ulong Name;
            public ushort Press;
            public bool Before, After, Entered, Settled;
            public int Frame;
        }
        private static readonly Cast[] _now = new Cast[NetManager.MaxSlots];
        private static readonly CastCount[,] _counts = new CastCount[NetManager.MaxSlots, InputState.Skills];

        private static readonly AccessTools.FieldRef<Player, bool> NextHand = AccessTools.FieldRefAccess<Player, bool>("playForehandAnim");
        private static readonly AccessTools.FieldRef<Player, bool> LastHand = AccessTools.FieldRefAccess<Player, bool>("forehandAnimPlayed");

        private static readonly System.Reflection.MethodInfo LastStroke = AccessTools.PropertyGetter(typeof(Player), "LastHandAnimStr");

        /// <summary>The last cast of the own wizard, for the other screens. 0 = none yet.</summary>
        internal static ulong OwnWord { get; private set; }

        private static int _ownBegan = -1; // the frame, until the steps are read
        private static byte _ownCut;

        /// <summary>What that cast cut short (CutWord). Read after the frame's game code: the last step before a dash is counted only when the game has already changed over.</summary>
        internal static byte OwnCut
        {
            get
            {
                if (_ownBegan >= 0) _ownCut = StepShots.CutWordOf(NetManager.OwnSlot, _ownBegan);
                _ownBegan = -1;
                return _ownCut;
            }
        }

#if DEBUG
        // For cast-hands: slot, cast, its number since the press, the hand of the next stroke.
        internal static Action<int, Player.SkillState, int, bool>? OnShown = null;

        // A stroke that this screen has not seen.
        internal static void Spoil(Player wizard)
        {
            NextHand(wizard) = !NextHand(wizard);
            LastHand(wizard) = !NextHand(wizard);
        }

        // For cast-hands: the next inputs say this, as if it were the last cast of the own wizard.
        internal static void SayInstead(ulong word) => OwnWord = word;

        private static void Shown(int slot, Player.SkillState cast) =>
            OnShown?.Invoke(slot, cast, AttackDice.LastCast(slot, Array.IndexOf(cast.parent.assignedSkills, cast)).Number, NextHand(cast.parent));
#endif

        private static void Init(BepInEx.Configuration.ConfigFile cfg) => Pump.Add(112, "hands of casts", SettleAll); // after "remote input"

        private static void Patch(Harmony h) =>
            h.Patch(AccessTools.Method(typeof(FSM), "ChangeState"), postfix: new HarmonyMethod(typeof(CastHands), nameof(Entered)));

        private static void OnSessionEnd()
        {
            Array.Clear(_now, 0, _now.Length);
            Array.Clear(_counts, 0, _counts.Length);
            OwnWord = 0;
            _ownBegan = -1;
            _ownCut = 0;
        }

        // The wizard, or what it made, went with its floor, and nobody asks for it again. Named here it would stay in memory with all that hangs on it.
        private static void ForgetGone()
        {
            for (int slot = 0; slot < _now.Length; slot++)
                if (_now[slot].State is Player.SkillState cast && cast.parent == null) _now[slot].State = null;
        }

        /// <summary>
        /// RefusedCasts: the host's wizard never made this cast of the own wizard, so the hand that strikes next is the one that did before it.
        /// Not if another arcana has struck since. Without this the own Shatter Stone began with the other hand than on the host
        /// (refused-sweep-earth 2026-12-28_08-23-47, 212.7 s).
        /// </summary>
        internal static void NeverWas(Player.SkillState cast, int slot)
        {
            if (slot < 0 || slot >= _now.Length || !ReferenceEquals(_now[slot].State, cast) || NextHand(cast.parent) == _now[slot].Before) return;
            NextHand(cast.parent) = _now[slot].Before;
            LastHand(cast.parent) = !_now[slot].Before;
        }

        /// <summary>This cast begins in this frame, and Begins was called for it.</summary>
        internal static bool HasNumber(int slot, Player.SkillState cast) => ReferenceEquals(_now[slot].State, cast) && _now[slot].Frame == Time.frameCount;

        /// <summary>This copy is still in a cast, and its player's own wizard has begun the next one already. Not while a cast begins here: that asks for itself.</summary>
        internal static bool IsBehindItsPlayer(int slot)
        {
            var now = _now[slot];
            return slot != NetManager.OwnSlot && now.Entered && now.State is Player.SkillState cast && cast.parent != null && ReferenceEquals(cast.parent.fsm.currentState, cast)
                && !SwingWays.IsBeginning(slot) && NetManager.IsPastCast(slot, now.Name, now.Press);
        }

        /// <summary>The next cast with this button of another player's wizard has begun on that player's own screen.</summary>
        internal static bool NextIsTold(int slot, int skill)
        {
            ulong name = NextName(slot, skill);
            return name == 0 || NetManager.HandTold(slot, name, NetManager.LastPress(slot, skill), out _, out _);
        }

        /// <summary>The same, and only if the word itself is here. cut: what that cast cut short there (CutWord).</summary>
        internal static bool NextHasBegun(int slot, int skill, out byte cut)
        {
            ulong name = NextName(slot, skill);
            ushort press = NetManager.LastPress(slot, skill);
            cut = NetManager.CutTold(slot, name, press);
            return name != 0 && NetManager.HandTold(slot, name, press, out _, out _);
        }

        /// <summary>ColdDashes: whether the dash that begins now was a plain one on its player's own screen. False: no word of it is here.</summary>
        internal static bool NextDashIsTold(int slot, int skill, out bool plain)
        {
            ulong name = NextName(slot, skill);
            bool told = NetManager.HandTold(slot, name, NetManager.LastPress(slot, skill), out bool before, out bool after);
            plain = told && HandWord.IsPlainDash(before, after);
            return told;
        }

        /// <summary>
        /// The casts of another player's wizard with the last press of this button, since the last blow or parry. here: on this screen. there: on that player's own, -1 = nothing is told.
        /// Whether one is missing or too many here is asked with these alone. Counted from the press on, one that a parry had stopped here only was made up for after it.
        /// </summary>
        internal static void InARow(int slot, int skill, out int here, out int there)
        {
            ushort press = NetManager.LastPress(slot, skill), blow = WizardHitSync.LastBlow(slot);
            here = _counts[slot, skill].Since(press, blow);
            there = NetManager.LastInARow(slot, skill, press, blow, here);
            if (there < 0 && AttackDice.CastsSincePress(slot, skill) > here) there = 0; // all that its player made were before that blow
        }

        private static ulong NextName(int slot, int skill)
        {
            var count = _counts[slot, skill]; // a copy
            return count.Next(skill, NetManager.LastPress(slot, skill), WizardHitSync.LastBlow(slot));
        }

        /// <summary>AttackDice: this cast begins and has its number; nothing has been shown or thrown yet.</summary>
        internal static void Begins(Player.SkillState cast, int slot, int skill)
        {
            var wizard = cast.parent;
            ushort press = AttackDice.LastCast(slot, skill).Press, blow = WizardHitSync.LastBlow(slot);
            if (slot != NetManager.OwnSlot && !ReferenceEquals(_now[slot].State, cast))
            {
                int number = NetManager.NumberAfter(slot, _now[slot].Name, skill, press, blow, _counts[slot, skill].Since(press, blow) + 1);
                if (number > 0) _counts[slot, skill].GoOnAt(press, blow, number);
            }
            ulong name = _counts[slot, skill].Next(skill, press, blow);
            if (slot != NetManager.OwnSlot && NetManager.HandTold(slot, name, press, out bool before, out _) && NextHand(wizard) != before) TurnRound(wizard, cast);
            _now[slot] = new Cast { State = cast, Name = name, Press = press, Before = NextHand(wizard), Frame = Time.frameCount };
            LateShots.Begins(slot, skill);
        }

        private static void Entered(FSM __instance)
        {
            if (!NetManager.SessionActive || !(__instance.currentState is Player.SkillState cast) || cast.parent == null) return;
            int slot = cast.parent.playerID;
            if (slot < 0 || slot >= _now.Length || !ReferenceEquals(_now[slot].State, cast) || _now[slot].Entered) return;
            _now[slot].Entered = true;
            _now[slot].After = NextHand(cast.parent);
#if DEBUG
            Shown(slot, cast);
#endif
            if (slot != NetManager.OwnSlot) Settle(slot);
            else if (_now[slot].Name != 0)
            {
                OwnWord = cast is Player.BaseDashState dash ? HandWord.OfDash(_now[slot].Name, _now[slot].Before, ColdDashes.IsPlain(dash)) : HandWord.Of(_now[slot].Name, _now[slot].Before, _now[slot].After);
                if (NetManager.IsConnected) _ownBegan = Time.frameCount;
            }
        }

        private static void SettleAll()
        {
            if (!NetManager.SessionActive) return;
            for (int slot = 0; slot < _now.Length; slot++)
                if (slot != NetManager.OwnSlot) Settle(slot);
        }

        // This wizard began before the word came. Until its first stroke it can still change hands; a volley goes on in turn.
        private static void Settle(int slot)
        {
            var now = _now[slot];
            if (now.State == null || !now.Entered || now.Settled) return;
            var wizard = now.State.parent;
            if (wizard == null || wizard.fsm == null || !ReferenceEquals(wizard.fsm.currentState, now.State))
            {
                _now[slot].State = null;
                return;
            }
            if (!NetManager.HandTold(slot, now.Name, now.Press, out bool before, out bool after)) return;
            _now[slot].Settled = true;
            if (now.State is Player.BaseDashState dash)
            {
                if (HandWord.IsPlainDash(before, after)) ColdDashes.WasPlainAfterAll(dash);
                after = before;
            }
            if (after == now.After || SwingWays.HasActed(now.State) && !(now.State is Player.ProjectileChainAttackState)) return;
            // These two hold what they made for the one hand; the next swing is right again.
            if (now.State is Player.EarthSpikeBasic || now.State is Player.UseIceChargeSwordBasic) return;
            TurnRound(wizard, now.State);
            if (now.Before != now.After) Show(wizard, now.State, Time.frameCount == now.Frame);
#if DEBUG
            Shown(slot, now.State);
#endif
        }

        private static void TurnRound(Player wizard, Player.SkillState cast)
        {
            NextHand(wizard) = !NextHand(wizard);
            LastHand(wizard) = !NextHand(wizard);
            ThrottledLog.Info("cast-hand", $"[Sync] P{wizard.playerID}'s {cast.skillID} has the other hand on its player's own screen; here too now.");
        }

        /// <summary>The wizard faces another way in the middle of this cast: the same picture from that side, as far as it was.</summary>
        internal static void ShowTurned(Player wizard, Player.SkillState cast)
        {
            Show(wizard, cast, false); // a stroke
            var clips = wizard.anim.GetCurrentAnimatorClipInfo(0);
            if (clips.Length == 0 || clips[0].clip == null || CopyFacing.IsStroke(clips[0].clip.name)) return;
            string picture = CopyFacing.WithoutSide(clips[0].clip.name);
            if (picture != "" && wizard.anim.HasState(0, Animator.StringToHash(picture + "Up")))
                Chaos.AnimatorExtensions.AnimationExtension.PlayDirectional(wizard.anim, picture, -1, wizard.anim.GetCurrentAnimatorStateInfo(0).normalizedTime);
        }

        // The stroke that the wizard is making, as far as it was, with the hand that LastHand says now.
        private static void Show(Player wizard, Player.SkillState cast, bool justBegun)
        {
            var anim = wizard.anim;
            float at = cast.animStartTime;
            if (!justBegun)
            {
                var clips = anim.GetCurrentAnimatorClipInfo(0);
                string shown = clips.Length > 0 && clips[0].clip != null ? clips[0].clip.name : "";
                if (!CopyFacing.IsStroke(shown)) return;
                at = Mathf.Max(at, anim.GetCurrentAnimatorStateInfo(0).normalizedTime);
            }
            if (cast is Player.MeleeAttackState swing) SwingWays.PlayAgain(swing, at);
            else Chaos.AnimatorExtensions.AnimationExtension.PlayDirectional(anim, (string)LastStroke.Invoke(wizard, null), -1, at);
        }
    }
}
