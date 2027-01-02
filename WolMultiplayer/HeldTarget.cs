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
        /// <summary>Whether such an arcana holds on to the one that it met.</summary>
        internal static bool Holds(Catcher by) =>
            by == Catcher.BlazingBlitz || by == Catcher.HeroicLeap || by == Catcher.TornadoKick || by == Catcher.ReboundRock || by == Catcher.Rogue || by == Catcher.ChaosBall
            || by == Catcher.CurrentBurst || by == Catcher.Bolas;

        /// <summary>The game asks whether whom these hold is dead, and lets go for good. Both take another one all the same: see GoOver and ArcanaMeets.WaitsAtTheDead. PatchCheck reads the game for it.</summary>
        internal static bool LetsGoOfTheDead(Catcher by) => by == Catcher.BlazingBlitz || by == Catcher.ChaosBall;

        /// <summary>The one that it met is dead or gone, as the game asks it, and the game will end the strikes in this frame.</summary>
        internal static bool HoldsTheDead(Player.UseBlazingBlitz blitz) => !blitz.comboFinished && MetTheDead(blitz);

        internal static bool MetTheDead(Player.UseBlazingBlitz blitz) => blitz.targetHit && IsDead(blitz.targetEntity);

        internal static bool IsDead(Entity? held) => held == null || held.currentStateName == "Dead" || held.hurtBoxTransform == null || held.rigidbody2D == null;

        /// <summary>It has no health left, and the news of its death is not here yet. The game goes to the last blow at a target with little health, and leaves that out at a dead one.</summary>
        internal static bool StrikesTheDying(Player.UseBlazingBlitz blitz) => blitz.finishedDashing && !blitz.comboFinished && MetTheDying(blitz);

        internal static bool MetTheDying(Player.UseBlazingBlitz blitz) => blitz.targetHit && !MetTheDead(blitz) && (blitz.targetEntity).health.CurrentHealthValue <= 0;

#if DEBUG
        internal static Entity? TargetOf(Player.UseBlazingBlitz blitz) => blitz.targetEntity;
        internal static bool IsAtItsLastBlow(Player.UseBlazingBlitz blitz) => blitz.comboFinished && !blitz.finalAttackFinished;
#endif

        /// <summary>As the game has it in each frame of the strikes.</summary>
        internal static void MayDashOut(Player.UseBlazingBlitz blitz) => blitz.CancelToDash(false);

        /// <summary>The host's holds this one. who: the state of the cast, or the rock. False: it holds nobody any more.</summary>
        internal static bool GoOver(Catcher by, object who, Entity target)
        {
            if (target.hurtBoxTransform == null) return false;
#if DEBUG
            _went = who;
#endif
            switch (by)
            {
                case Catcher.BlazingBlitz: return Combo((Player.UseBlazingBlitz)who, target);
                case Catcher.HeroicLeap: return Leap((Player.UseHeroicLeap)who, target);
                case Catcher.TornadoKick:
                    var whirl = ((Player.UseTornadoKick)who).currentTK;
                    if (whirl == null || !whirl.targetHit || whirl.hitComplete) return false;
                    whirl.followEntity = target;
                    whirl.followTrans = target.hurtBoxTransform;
                    whirl.transform.position = target.hurtBoxTransform.position;
                    return true;
                case Catcher.ReboundRock:
                    var rock = (EarthRebound)who;
                    if (rock == null || !rock.targetHit || rock.destroyQueued) return false;
                    rock.followTrans = target.hurtBoxTransform;
                    return true;
                case Catcher.Rogue:
                    var rogue = (PhantomRogue)who;
                    if (rogue == null || !rogue.targetHit || rogue.destroyQueued) return false;
                    rogue.targetEntity = target; // it aims anew at each strike
                    return true;
                case Catcher.ChaosBall:
                    // The ball itself has gone at the touch. Those around it wait for a moment and then set out.
                    bool any = false;
                    if (((ChaosBall)who).subProjList is { } small)
                        foreach (var one in small)
                        {
                            if (one == null || !one.gameObject.activeInHierarchy || !one.isHoming) continue;
                            one.targetEntity = target;
                            one.targetTrans = target.hurtBoxTransform;
                            one.isMain = false; // where its target was dead the game has made it one that flies straight on, for good
                            any = true;
#if DEBUG
                            _went = one;
#endif
                        }
                    return any;
                case Catcher.Bolas:
                    // It glides to the one that it met and opens there. Found by the guard (tools/PatchCheck/MetOther.cs), never seen in a run.
                    var bolas = (PoisonBolasProjectile)who;
                    if (bolas == null || !bolas.gameObject.activeInHierarchy || !bolas.targetHit || HasBurst(bolas) || ReferenceEquals(bolas.targetEntity, target)) return false;
                    bolas.targetEntity = target;
                    return true;
                case Catcher.CurrentBurst:
                    // Springing back, or its lightning is there already and strikes on. That goes on after the bolt.
                    var burst = (CurrentBurst)who;
                    var lightning = LightningOf(burst);
                    if (lightning != null) lightning.targetTrans = target.hurtBoxTransform;
                    if (lightning == null && (burst == null || !burst.targetHit)) return false;
                    if (burst != null) burst.targetTrans = target.hurtBoxTransform;
                    return true;
                default: return false;
            }
        }

        /// <summary>It opens a quarter of a second after its touch and lies there unseen for half a second more: to move it then changes nothing.</summary>
        internal static bool HasBurst(object who) => who is PoisonBolasProjectile bolas && bolas.attackCompleted;

        // It can be read of a bolt that is gone too.
        private static LightningStream? LightningOf(CurrentBurst bolt) => ReferenceEquals(bolt, null) ? null : bolt.currentLS;

#if DEBUG
        private static object? _went;

        /// <summary>For the test: whom the last one that went over holds now.</summary>
        internal static Entity? Held()
        {
            if (_went is EarthRebound rock) return rock == null || rock.followTrans == null ? null : rock.followTrans.GetComponentInParent<Entity>();
            if (_went is Player.UseTornadoKick kick)
            {
                var whirl = kick.currentTK;
                return whirl == null ? null : whirl.followEntity;
            }
            if (_went is CurrentBurst bolt)
            {
                var aim = LightningOf(bolt) is LightningStream lightning && lightning != null ? lightning.targetTrans : bolt == null ? null : bolt.targetTrans;
                return aim == null ? null : aim.GetComponentInParent<Entity>();
            }
            if (_went is ChaosBall small && small.isMain) return null; // it flies straight on, whomever it has in mind
            return _went switch
            {
                null => null,
                Player.UseBlazingBlitz blitz => blitz.targetEntity,
                Player.UseHeroicLeap leap => leap.targetEntity,
                PhantomRogue rogue => rogue.targetEntity,
                ChaosBall ball => ball.targetEntity,
                PoisonBolasProjectile bolas => bolas.targetEntity,
                _ => throw new System.InvalidOperationException($"{_went.GetType()} holds nobody")
            };
        }

        internal static void Forget() => _went = null;

        /// <summary>For the test: this one did nothing at its own touch and now goes for whom the word names. Of a Chaos Ball the last of the small balls that it has just let go.</summary>
        internal static void MetByWord(Catcher by, object who)
        {
            if (by == Catcher.Rogue) _went = who;
            else if (by == Catcher.ChaosBall && ((ChaosBall)who).subProjList is { } small && small.Count > 0) _went = small[small.Count - 1];
        }

        /// <summary>For the test: the small balls around a dead one wait no longer before they fly to it.</summary>
        internal static void SetOutAtTheDead()
        {
            foreach (var ball in AutoTest.SceneThings.All<ChaosBall>())
                if (ball != null && ball.gameObject.activeInHierarchy && ball.isHoming && !ball.homingStarted && IsDead(ball.targetEntity))
                    ChaosStopwatch.Stop(ball.homingStopwatchID);
        }

        internal static void ForgetGone()
        {
            if (_went != null && GoneThings.IsGone(_went)) _went = null;
        }
#endif

        private static bool Runs(Player.SkillState state) => state.parent != null && state.parent.fsm != null && ReferenceEquals(state.parent.fsm.currentState, state);

        private static bool Combo(Player.UseBlazingBlitz state, Entity target)
        {
            if (!Runs(state) || state.comboFinished) return false;
            // The signature's cannot be pushed or killed while it is held.
            if (state.isUltimate) state.SetTargetEntityImmunity(false);
            state.targetEntity = target;
            state.targetGrabbed = target.health != null && !target.health.ignoreGrab;
            state.targetCanBeMoved = false; // asked anew at the next blow
            // As the game has it: so far is its middle above its feet.
            state.targetOffset = new Vector2(0f, target.hurtBoxTransform.position.y - target.transform.position.y - 0.9f);
            if (state.isUltimate) state.SetTargetEntityImmunity(true);
            return true;
        }

        /// <summary>Host: this leap takes somebody along. It leaves behind who has a shield or cannot be moved.</summary>
        internal static bool TakesAlong(Player.UseHeroicLeap leap) => leap.targetGrabbed;

        /// <summary>The host's leap takes nobody along: it met nobody, or one that has a shield there. The wizard leaps on alone, with the picture of that, and who was carried here
        /// stays where it is until its own place comes. Null: nobody was carried, or it has landed.</summary>
        internal static Entity? LetGo(Player.UseHeroicLeap leap)
        {
            if (!Runs(leap) || leap.hasLanded || leap.targetReleased || !leap.targetGrabbed) return null;
            var carried = leap.targetEntity;
            bool flies = leap.hasJumped;
            if (flies) leap.ToggleObjects(true); // gives it back its shadow, its feet and its hurt box
            leap.targetEntity = null;
            leap.targetGrabbed = false;
            if (flies) leap.ToggleObjects(false);
            if (carried == null) return null;
            carried.ignorePrevHitStunDuration = false;
            if (carried is Player wizard && wizard.playerID == NetManager.OwnSlot) OwnActionPrediction.IsElsewhere();
            return carried;
        }

        private static bool Leap(Player.UseHeroicLeap state, Entity target)
        {
            if (!Runs(state) || state.hasLanded || state.targetReleased) return false;
            // In the air the game has taken the shadow, the feet and the hurt box of the one that is carried. The first one gets them back.
            bool flies = state.hasJumped;
            if (flies) state.ToggleObjects(true);
            var first = state.targetEntity;
            if (first != null) first.ignorePrevHitStunDuration = false;
            bool carried = target.health != null && !target.health.ignoreGrab && target.health.shieldStat.CurrentValue <= 0f;
            state.targetEntity = carried ? target : null;
            state.targetGrabbed = carried;
            if (carried) target.ignorePrevHitStunDuration = true;
            if (flies) state.ToggleObjects(false);
            return true;
        }
    }
}
