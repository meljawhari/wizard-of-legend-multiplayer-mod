using System.Reflection;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Guest: some arcana hold on to the one that they met first: a Blazing Blitz strikes it again and again, a Heroic Leap takes it along through
    // the air, the whirl of a Tornado Kick goes where it goes, the rock of an Earth Rebound sticks to it, a phantom rogue strikes back at it, and the small balls of a Chaos Ball fly to it. Where two stand close together, which of them is
    // touched first is up to the physics of each screen. The host's Blazing Blitz held one enemy and a guest's the other one, for all of its nine blows
    // (moments-random 2026-12-28_22-25-18, 290.8 s; again in 22-57-42, 299.5 s). ArcanaMeets heard the host's word and took it for known.
    // Now the guest's goes over to the one that the host's holds. The wizard keeps its cast and its place: only whom it holds changes.
    // A bolt of Current Burst springs back and then sends lightning at the one that it met: for half a second it struck another one on one guest than on the host
    // (playthrough-earth 2026-12-30_14-49-56, 502.9 and 612.2 s). It was taken for one that only stops.
    // Those that only stop, burst or go off at the first one need nothing: their place is put right in ArcanaMeets and by the wizard's own.
    // coverage/met-other.tsv has the answer for each arcana, and tools/PatchCheck fails for one that keeps in mind whom it met and does not go over.
    internal static class HeldTarget
    {
        private static FieldInfo Field(object of, string name) =>
            AccessTools.Field(of.GetType(), name) ?? throw new System.MissingFieldException(of.GetType().Name, name);

        private static bool Is(object of, string flag) => (bool)Field(of, flag).GetValue(of);
        private static void Set(object of, string name, object? value) => Field(of, name).SetValue(of, value);
        private static void Call(object of, string method, bool on) => AccessTools.Method(of.GetType(), method).Invoke(of, new object[] { on });

        /// <summary>Whether such an arcana holds on to the one that it met.</summary>
        internal static bool Holds(Catcher by) =>
            by == Catcher.BlazingBlitz || by == Catcher.HeroicLeap || by == Catcher.TornadoKick || by == Catcher.ReboundRock || by == Catcher.Rogue || by == Catcher.ChaosBall
            || by == Catcher.CurrentBurst || by == Catcher.Bolas;

        /// <summary>The game asks whether whom these hold is dead, and lets go for good. Both take another one all the same: see GoOver and ArcanaMeets.WaitsAtTheDead. PatchCheck reads the game for it.</summary>
        internal static bool LetsGoOfTheDead(Catcher by) => by == Catcher.BlazingBlitz || by == Catcher.ChaosBall;

        /// <summary>The one that it met is dead or gone, as the game asks it, and the game will end the strikes in this frame.</summary>
        internal static bool HoldsTheDead(Player.UseBlazingBlitz blitz) => !Is(blitz, "comboFinished") && MetTheDead(blitz);

        internal static bool MetTheDead(Player.UseBlazingBlitz blitz) => Is(blitz, "targetHit") && IsDead((Entity)Field(blitz, "targetEntity").GetValue(blitz));

        internal static bool IsDead(Entity? held) => held == null || held.currentStateName == "Dead" || held.hurtBoxTransform == null || held.rigidbody2D == null;

        /// <summary>It has no health left, and the news of its death is not here yet. The game goes to the last blow at a target with little health, and leaves that out at a dead one.</summary>
        internal static bool StrikesTheDying(Player.UseBlazingBlitz blitz) => Is(blitz, "finishedDashing") && !Is(blitz, "comboFinished") && MetTheDying(blitz);

        internal static bool MetTheDying(Player.UseBlazingBlitz blitz) => Is(blitz, "targetHit") && !MetTheDead(blitz) && ((Entity)Field(blitz, "targetEntity").GetValue(blitz)).health.CurrentHealthValue <= 0;

#if DEBUG
        internal static Entity? TargetOf(Player.UseBlazingBlitz blitz) => (Entity)Field(blitz, "targetEntity").GetValue(blitz);
        internal static bool IsAtItsLastBlow(Player.UseBlazingBlitz blitz) => Is(blitz, "comboFinished") && !Is(blitz, "finalAttackFinished");
#endif

        /// <summary>As the game has it in each frame of the strikes.</summary>
        internal static void MayDashOut(Player.UseBlazingBlitz blitz) => Call(blitz, "CancelToDash", false);

        /// <summary>The host's holds this one. who: the state of the cast, or the rock. False: it holds nobody any more.</summary>
        internal static bool GoOver(Catcher by, object who, Entity target)
        {
            if (target.hurtBoxTransform == null) return false;
#if DEBUG
            _went = who;
#endif
            switch (by)
            {
                case Catcher.BlazingBlitz: return Combo((Player.SkillState)who, target);
                case Catcher.HeroicLeap: return Leap((Player.SkillState)who, target);
                case Catcher.TornadoKick:
                    var whirl = (TornadoKickBase)Field(who, "currentTK").GetValue(who);
                    if (whirl == null || !Is(whirl, "targetHit") || Is(whirl, "hitComplete")) return false;
                    Set(whirl, "followEntity", target);
                    Set(whirl, "followTrans", target.hurtBoxTransform);
                    whirl.transform.position = target.hurtBoxTransform.position;
                    return true;
                case Catcher.ReboundRock:
                    var rock = (EarthRebound)who;
                    if (rock == null || !Is(rock, "targetHit") || Is(rock, "destroyQueued")) return false;
                    rock.followTrans = target.hurtBoxTransform;
                    return true;
                case Catcher.Rogue:
                    var rogue = (PhantomRogue)who;
                    if (rogue == null || !Is(rogue, "targetHit") || Is(rogue, "destroyQueued")) return false;
                    Set(rogue, "targetEntity", target); // it aims anew at each strike
                    return true;
                case Catcher.ChaosBall:
                    // The ball itself has gone at the touch. Those around it wait for a moment and then set out.
                    bool any = false;
                    if (Field(who, "subProjList").GetValue(who) is System.Collections.Generic.List<ChaosBall> small)
                        foreach (var one in small)
                        {
                            if (one == null || !one.gameObject.activeInHierarchy || !Is(one, "isHoming")) continue;
                            Set(one, "targetEntity", target);
                            Set(one, "targetTrans", target.hurtBoxTransform);
                            Set(one, "isMain", false); // where its target was dead the game has made it one that flies straight on, for good
                            any = true;
#if DEBUG
                            _went = one;
#endif
                        }
                    return any;
                case Catcher.Bolas:
                    // It glides to the one that it met and opens there. Found by the guard (tools/PatchCheck/MetOther.cs), never seen in a run.
                    var bolas = (PoisonBolasProjectile)who;
                    if (bolas == null || !bolas.gameObject.activeInHierarchy || !Is(bolas, "targetHit") || HasBurst(bolas) || ReferenceEquals(Field(bolas, "targetEntity").GetValue(bolas), target)) return false;
                    Set(bolas, "targetEntity", target);
                    return true;
                case Catcher.CurrentBurst:
                    // Springing back, or its lightning is there already and strikes on. That goes on after the bolt.
                    var burst = (CurrentBurst)who;
                    var lightning = LightningOf(burst);
                    if (lightning != null) lightning.targetTrans = target.hurtBoxTransform;
                    if (lightning == null && (burst == null || !Is(burst, "targetHit"))) return false;
                    if (burst != null) Set(burst, "targetTrans", target.hurtBoxTransform);
                    return true;
                default: return false;
            }
        }

        /// <summary>It opens a quarter of a second after its touch and lies there unseen for half a second more: to move it then changes nothing.</summary>
        internal static bool HasBurst(object who) => who is PoisonBolasProjectile bolas && Is(bolas, "attackCompleted");

        // It can be read of a bolt that is gone too.
        private static LightningStream? LightningOf(CurrentBurst bolt) => ReferenceEquals(bolt, null) ? null : (LightningStream?)Field(bolt, "currentLS").GetValue(bolt);

#if DEBUG
        private static object? _went;

        /// <summary>For the test: whom the last one that went over holds now.</summary>
        internal static Entity? Held()
        {
            if (_went is EarthRebound rock) return rock == null || rock.followTrans == null ? null : rock.followTrans.GetComponentInParent<Entity>();
            if (_went is Player.UseTornadoKick)
            {
                var whirl = (TornadoKickBase)Field(_went, "currentTK").GetValue(_went);
                return whirl == null ? null : (Entity)Field(whirl, "followEntity").GetValue(whirl);
            }
            if (_went is CurrentBurst bolt)
            {
                var aim = LightningOf(bolt) is LightningStream lightning && lightning != null ? lightning.targetTrans : bolt == null ? null : (Transform)Field(bolt, "targetTrans").GetValue(bolt);
                return aim == null ? null : aim.GetComponentInParent<Entity>();
            }
            if (_went is ChaosBall small && Is(small, "isMain")) return null; // it flies straight on, whomever it has in mind
            return _went == null ? null : (Entity)Field(_went, "targetEntity").GetValue(_went);
        }

        internal static void Forget() => _went = null;

        /// <summary>For the test: this one did nothing at its own touch and now goes for whom the word names. Of a Chaos Ball the last of the small balls that it has just let go.</summary>
        internal static void MetByWord(Catcher by, object who)
        {
            if (by == Catcher.Rogue) _went = who;
            else if (by == Catcher.ChaosBall && Field(who, "subProjList").GetValue(who) is System.Collections.Generic.List<ChaosBall> small && small.Count > 0) _went = small[small.Count - 1];
        }

        /// <summary>For the test: the small balls around a dead one wait no longer before they fly to it.</summary>
        internal static void SetOutAtTheDead()
        {
            foreach (var ball in AutoTest.SceneThings.All<ChaosBall>())
                if (ball != null && ball.gameObject.activeInHierarchy && Is(ball, "isHoming") && !Is(ball, "homingStarted") && IsDead((Entity)Field(ball, "targetEntity").GetValue(ball)))
                    ChaosStopwatch.Stop((int)Field(ball, "homingStopwatchID").GetValue(ball));
        }

        internal static void ForgetGone()
        {
            if (_went != null && GoneThings.IsGone(_went)) _went = null;
        }
#endif

        private static bool Runs(Player.SkillState state) => state.parent != null && state.parent.fsm != null && ReferenceEquals(state.parent.fsm.currentState, state);

        private static bool Combo(Player.SkillState state, Entity target)
        {
            if (!Runs(state) || Is(state, "comboFinished")) return false;
            // The signature's cannot be pushed or killed while it is held.
            if (state.isUltimate) Call(state, "SetTargetEntityImmunity", false);
            Set(state, "targetEntity", target);
            Set(state, "targetGrabbed", target.health != null && !target.health.ignoreGrab);
            Set(state, "targetCanBeMoved", false); // asked anew at the next blow
            // As the game has it: so far is its middle above its feet.
            Set(state, "targetOffset", new Vector2(0f, target.hurtBoxTransform.position.y - target.transform.position.y - 0.9f));
            if (state.isUltimate) Call(state, "SetTargetEntityImmunity", true);
            return true;
        }

        /// <summary>Host: this leap takes somebody along. It leaves behind who has a shield or cannot be moved.</summary>
        internal static bool TakesAlong(Player.UseHeroicLeap leap) => Is(leap, "targetGrabbed");

        /// <summary>The host's leap takes nobody along: it met nobody, or one that has a shield there. The wizard leaps on alone, with the picture of that, and who was carried here
        /// stays where it is until its own place comes. Null: nobody was carried, or it has landed.</summary>
        internal static Entity? LetGo(Player.UseHeroicLeap leap)
        {
            if (!Runs(leap) || Is(leap, "hasLanded") || Is(leap, "targetReleased") || !Is(leap, "targetGrabbed")) return null;
            var carried = (Entity)Field(leap, "targetEntity").GetValue(leap);
            bool flies = Is(leap, "hasJumped");
            if (flies) Call(leap, "ToggleObjects", true); // gives it back its shadow, its feet and its hurt box
            Set(leap, "targetEntity", null);
            Set(leap, "targetGrabbed", false);
            if (flies) Call(leap, "ToggleObjects", false);
            if (carried == null) return null;
            carried.ignorePrevHitStunDuration = false;
            if (carried is Player wizard && wizard.playerID == NetManager.OwnSlot) OwnActionPrediction.IsElsewhere();
            return carried;
        }

        private static bool Leap(Player.SkillState state, Entity target)
        {
            if (!Runs(state) || Is(state, "hasLanded") || Is(state, "targetReleased")) return false;
            // In the air the game has taken the shadow, the feet and the hurt box of the one that is carried. The first one gets them back.
            bool flies = Is(state, "hasJumped");
            if (flies) Call(state, "ToggleObjects", true);
            var first = (Entity)Field(state, "targetEntity").GetValue(state);
            if (first != null) first.ignorePrevHitStunDuration = false;
            bool carried = target.health != null && !target.health.ignoreGrab && target.health.shieldStat.CurrentValue <= 0f;
            Set(state, "targetEntity", carried ? target : null);
            Set(state, "targetGrabbed", carried);
            if (carried) target.ignorePrevHitStunDuration = true;
            if (flies) Call(state, "ToggleObjects", false);
            return true;
        }
    }
}
