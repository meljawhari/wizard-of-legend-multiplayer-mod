using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Some arcana move first and strike at the end of it: a leap when it has landed, Vine Jump as its vine comes back, Shield Charge
    // as the shield bursts. The game notes them as cast long before that. When the host's wizard was hit in the moment after the
    // strike, a guest whose copy was a few milliseconds behind heard of the blow first: the blow ended the cast, and that screen never
    // had the strike that hurt on the host (moments-4 2026-12-28_20-45-47, 33.6 s; moments-2 2026-12-28_20-49-13, 65.8 s).
    // So the strike counts among what a cast has made (LateShots), which the news of a blow, a fall or a death names already, and a
    // copy that is behind makes it before the news is shown.
    [ModFeature]
    internal static class LateStrikes
    {
        internal sealed class Kind
        {
            public Type State = null!;
            public string Method = "", Flag = ""; // the game's method that strikes, and the field that says so; no field: each call strikes
            public bool Struck;                   // what the field says once it has struck
            public bool Counted;                  // what it throws is in CastThings already
            public Action<Player, Player.SkillState> Strike = null!;
            public Action<Player.SkillState, Func<bool>>? First; // what it makes on the way there, one after the other as long as some are missing
            public Type? Stands; // what the strike leaves there for a second or so, see TakeAhead
            public Func<Player.SkillState, bool>? Has; // instead of a field of the cast: what it made says so
            public Action<Player.SkillState>? TakeBack; // the strike itself can still be taken back
            public FieldInfo? Says;
            public MethodInfo Game = null!;

            internal bool Knows => Says != null || Has != null;
            internal bool HasStruck(Player.SkillState cast) => Has != null ? Has(cast) : Says != null && (bool)Says.GetValue(cast) == Struck;
        }

        private static readonly List<Kind> _kinds = new List<Kind>
        {
            // A leap says that a strike is due as it lands, and strikes in one of the next frames.
            Leap(typeof(Player.UseEarthJump), "attackQueued"),
            Leap(typeof(Player.UseFlameLeap), "attackQueued"),
            Leap(typeof(Player.UseWaterSlam), "attackQueued", counted: true),
            Leap(typeof(Player.UseThunderDrop), "attackQueued", stands: typeof(ThunderBlast)), // of the upgraded one: it strikes a second later
            Leap(typeof(Player.UseRisingDragon), "slamQueued"),
            Leap(typeof(Player.UseWhirlpool), "slamQueued"),
            Leap(typeof(Player.UseWindSlam), "atkQueued"),
            new Kind { State = typeof(Player.UseEarthRebound), Method = "OnLanding", Flag = "hasLanded", Struck = true, Strike = LandRebound },
            new Kind { State = typeof(Player.UseHeroicLeap), Method = "Update", Flag = "targetReleased", Struck = true, Strike = EndHeroicLeap, Stands = typeof(Tornado), First = LeapOff },
            new Kind { State = typeof(Player.UseTornadoKick), Method = "Update", Flag = "kickStarted", Struck = true, Strike = Kick },
            // These two stand still, but it is the same: the boulder is thrown, the rock is kicked to pieces, long after the cast began.
            new Kind { State = typeof(Player.UseThrowBoulder), Method = "Update", Flag = "boulderThrown", Struck = true, Strike = Throw },
            // The hammer is swung around the wizard first, and the last spin of a charged scythe comes after the others: both by a step of the physics. The host's wizard threw its hammer 2 ms before it
            // died, and on another player's screen it was still swung and burst in the hand, 2.2 units away (moments-3 2026-12-30_22-43-52, 163.2 s).
            new Kind { State = typeof(Player.UseHammerThrow), Method = "FixedUpdate", Flag = "spinCompleted", Struck = true, Strike = ThrowHammer },
            new Kind { State = typeof(Player.UseChaosScytheBasic), Method = "FixedUpdate", Flag = "atkCompleted", Struck = true, Strike = SpinLast },
            new Kind { State = typeof(Player.UseShatterStone), Method = "Update", Flag = "shatterComplete", Struck = true, Strike = Shatter },
            new Kind { State = typeof(Player.UseMortalCoil), Method = "Update", Flag = "retAnimPlayed", Struck = true, Strike = EndCoil, Stands = typeof(ChaosCircle) },
            // It strikes when its breath can no longer be stopped. The breath comes to that by itself (DragonBreaths.cs), and at the latest the cast does, with its last step.
            new Kind { State = typeof(Player.UseDragonBreath), Method = "ExecuteSkill", Struck = true, Has = DragonBreaths.IsCertain, Strike = DragonBreaths.Strike, TakeBack = DragonBreaths.TakeBack },
            // One swirl after the other.
            new Kind { State = typeof(Player.UseFlameSwirl), Method = "StartFlameSwirl", Strike = Swirl },
            // These two strike whom they met on the way. A copy that met nobody has nothing to strike: see ArcanaMeets.
            new Kind { State = typeof(Player.UseBlazingBlitz), Method = "Update", Flag = "finalAttackFinished", Struck = true, Strike = EndBlitz, First = BlowByBlow },
            new Kind { State = typeof(Player.UseFlameWolf), Method = "Update", Flag = "atkCompleted", Struck = true, Strike = EndWolf },
        };

        private static Kind Leap(Type state, string flag, bool counted = false, Type? stands = null) =>
            new Kind { State = state, Method = "Update", Flag = flag, Struck = false, Counted = counted, Stands = stands, Strike = (wizard, cast) => Slam(wizard, (Player.BaseJumpState)cast) };

        internal static Kind? KindOf(Player.SkillState cast) => _kinds.Find(kind => kind.State == cast.GetType());

        internal static bool Owing; // what runs now is made up for: it waits for no word (StepWays)

#if DEBUG
        internal static readonly int[] Struck = new int[NetManager.MaxSlots], MadeUp = new int[NetManager.MaxSlots]; // for landing-cut
        internal static float StruckAt(int slot) => _struckAt[slot];
        internal static IEnumerable<MethodInfo> Strikers => _kinds.ConvertAll(kind => Method(kind.State, kind.Method));
#endif

        private static void OnSessionEnd()
        {
            _noted = false;
            Array.Clear(_struckAt, 0, _struckAt.Length);
            Array.Clear(_struckIn, 0, _struckIn.Length);
#if DEBUG
            Array.Clear(Struck, 0, Struck.Length);
            Array.Clear(MadeUp, 0, MadeUp.Length);
#endif
            Owing = false;
        }

        private static IEnumerable<Action> PatchParts(Harmony h)
        {
            foreach (var each in _kinds)
            {
                var kind = each;
                yield return () =>
                {
                    if (kind.Flag.Length > 0) kind.Says = Field(kind.State, kind.Flag);
                    kind.Game = Method(kind.State, kind.Method);
                    h.Patch(kind.Game, prefix: new HarmonyMethod(typeof(LateStrikes), nameof(Before)), postfix: new HarmonyMethod(typeof(LateStrikes), nameof(After)));
                };
            }
        }

        private static FieldInfo Field(Type type, string name) => AccessTools.Field(type, name) ?? throw new MissingFieldException(type.Name, name);
        private static MethodInfo Method(Type type, string name) => AccessTools.Method(type, name) ?? throw new MissingMethodException(type.Name, name);

        private static void Before(Player.SkillState __instance, out bool __state) =>
            __state = NetManager.IsConnected && KindOf(__instance) is Kind kind && !kind.HasStruck(__instance);

        private static void After(Player.SkillState __instance, bool __state)
        {
            if (!__state || !(KindOf(__instance) is Kind kind) || kind.Knows && !kind.HasStruck(__instance)) return;
            int slot = __instance.parent == null ? -1 : __instance.parent.playerID;
            if (slot >= 0 && slot < _struckAt.Length)
            {
                _struckAt[slot] = Time.unscaledTime;
                _struckIn[slot] = Time.frameCount;
            }
#if DEBUG
            if (slot >= 0 && slot < Struck.Length) Struck[slot]++;
#endif
            if (!kind.Counted) LateShots.HasStruck(__instance);
            StepShots.HasStruck(__instance);
            _noted = true;
        }

        /// <summary>What the cast made has come to its strike, and not the cast itself.</summary>
        internal static void HasStruck(Player.SkillState cast) => After(cast, true);

        private static readonly float[] _struckAt = new float[NetManager.MaxSlots]; // by wizard: its last strike of this kind, unscaled time
        private static readonly int[] _struckIn = new int[NetManager.MaxSlots];     // the same, the frame

        /// <summary>Guest: the host's wizard was stopped before the strike at the end of this cast, and here it has struck: a guest's own wizard is ahead by the way there and back.
        /// A burst is over at once, as with every spell. What stands there goes out: the storm of Mortal Coil struck on for 1.5 s, and nobody was hurt by it.
        /// So does what the arcana itself sounded and showed with the strike. RefusedSounds.WorkNeverCame does not see to that: a Thunder Drop counts as done from its first frame on, and its clap
        /// went on without the blast (landing-cut-versus 2026-12-31_23-10-36, 153.4 s).</summary>
        internal static void TakeAhead(Player wizard, CastId cast)
        {
            int slot = wizard.playerID;
            if (cast.Skill < 0 || cast.Skill >= wizard.assignedSkills.Length || !(AttackDice.CastBy(wizard, cast.Skill, cast.Press) is Player.SkillState arcana) || !(KindOf(arcana) is Kind kind)) return;
            RefusedSounds.StrikeNeverCame(slot, cast, _struckIn[slot]);
            if (cast.Equals(AttackDice.LastCast(slot, cast.Skill))) kind.TakeBack?.Invoke(arcana);
            if (!(kind.Stands is Type stands)) return;
            int gone = RefusedThings.TakeOfCast(slot, cast, stands, false, since: _struckAt[slot]);
            if (gone > 0) ThrottledLog.Info("strike-ahead", $"[Shots] P{slot}: {arcana.skillID} struck here, and the host's wizard was stopped before it; {stands.Name} goes out");
        }

        private static bool _noted; // the strike that is made up for went through the game's own step

        /// <summary>Guest: the host's wizard had struck with this cast before it was stopped, and the copy here has not. Before the blow, fall or
        /// death is shown.</summary>
        internal static bool StrikeOwed(Player wizard, int skill, Func<bool> isBehind)
        {
            if (!(wizard.fsm.currentState is Player.SkillState cast) || skill < 0 || skill >= wizard.assignedSkills.Length
                || !ReferenceEquals(wizard.assignedSkills[skill], cast) || !(KindOf(cast) is Kind kind)
                || kind.Struck && kind.HasStruck(cast)) return false; // a leap says that nothing is due before it has landed, too: see Slam
#if DEBUG
            int before = Struck[wizard.playerID];
#endif
            _noted = false;
            Owing = true;
            try
            {
                kind.First?.Invoke(cast, isBehind);
                if (isBehind()) kind.Strike(wizard, cast);
            }
            finally
            {
                Owing = false;
            }
            // Shatter Stone and Mortal Coil are struck without that step.
            if (!_noted && kind.Knows && kind.Struck && kind.HasStruck(cast)) After(cast, true);
#if DEBUG
            MadeUp[wizard.playerID] += Struck[wizard.playerID] - before;
#endif
            ThrottledLog.Info("strike-owed", $"[Shots] P{wizard.playerID}: {cast.skillID} had struck on the host before it was stopped; struck here too");
            return true;
        }

        private static readonly AccessTools.FieldRef<Player.BaseJumpState, ThrownItem> Flight = AccessTools.FieldRefAccess<Player.BaseJumpState, ThrownItem>("parentThrow");
        private static readonly AccessTools.FieldRef<Player.BaseJumpState, bool> HasLanded = AccessTools.FieldRefAccess<Player.BaseJumpState, bool>("hasLanded");

        // The host's wizard came down where the leap goes, and so does this one, a little early.
        private static void ComeDown(Player wizard, ThrownItem? flight)
        {
            if (flight == null || flight.throwComplete) return;
            Vector2 at = flight.targetPosition;
            wizard.transform.position = new Vector3(at.x, at.y, wizard.transform.position.z);
            wizard.rigidbody2D.position = at;
            WizardFlights.EndAt(flight, at); // it would carry the wizard on, against the push of the blow
        }

        private static void Slam(Player wizard, Player.BaseJumpState leap)
        {
            // It flies to its place first, and only over that place it drops.
            if (leap is Player.UseThunderDrop && !(bool)Field(leap.GetType(), "moveCompleted").GetValue(leap)) return;
            if (!HasLanded(leap))
            {
                ComeDown(wizard, Flight(leap));
                leap.OnLanding();
            }
            // One frame with the picture of the slam comes before the strike.
            for (int i = 0; i < 2 && !KindOf(leap)!.HasStruck(leap); i++) leap.Update();
        }

        private static void LandRebound(Player wizard, Player.SkillState cast)
        {
            var leap = (Player.UseEarthRebound)cast;
            if (HasLanded(leap) || !(bool)Field(typeof(Player.UseEarthRebound), "jumpStarted").GetValue(leap)) return;
            ComeDown(wizard, Flight(leap));
            leap.OnLanding();
        }

        // Its first tornado comes as it leaps off, a tenth of a second and more before its last blow. Every screen counts it (StepShots.Counted). A guest's own wizard had leapt off 8 ms before the host's word came
        // that it had been hit in its dash, and the tornado stood there for half a second on that screen alone (moments-4 2027-01-01_03-00-23, 326.2 s). One that is behind leaps off now.
        private static void LeapOff(Player.SkillState cast, Func<bool> isBehind)
        {
            var type = typeof(Player.UseHeroicLeap);
            if (!isBehind() || (bool)Field(type, "hasJumped").GetValue(cast)) return;
            cast.parent.movement.EndMovement();
            Field(type, "finishedDashing").SetValue(cast, true);
            cast.Update();
        }

        private static void EndHeroicLeap(Player wizard, Player.SkillState cast)
        {
            var type = typeof(Player.UseHeroicLeap);
            if (!(bool)Field(type, "hasJumped").GetValue(cast)) return;
            if (!(bool)Field(type, "hasLanded").GetValue(cast))
            {
                ComeDown(wizard, (ThrownItem)Field(type, "parentThrow").GetValue(cast));
                Method(type, "OnLanding").Invoke(cast, null);
            }
            cast.Update();
        }

        private static void Kick(Player wizard, Player.SkillState cast)
        {
            Stop(cast, "kickStopwatch");
            cast.Update();
        }

        private static void Throw(Player wizard, Player.SkillState cast)
        {
            var type = typeof(Player.UseThrowBoulder);
            Stop(cast, "riseStopwatch");
            for (int i = 0; i < 2 && !(bool)Field(type, "boulderThrown").GetValue(cast); i++) // the first only begins the wait for the second
            {
                cast.Update();
                Stop(cast, "delayStopwatch");
            }
        }

        // It has gone round, and flies the way that its player's screen told.
        private static void ThrowHammer(Player wizard, Player.SkillState cast)
        {
            if (!(bool)Field(typeof(Player.UseHammerThrow), "spinStarted").GetValue(cast)) cast.ExecuteSkill(); // it has no hammer yet
            if (HeldShots.HammerIn(cast) == null) return;
            StepWays.AimHammer((Player.UseHammerThrow)cast);
            Stop(cast, "spinStopwatch");
            cast.FixedUpdate();
        }

        // Only a charged swing spins on after its first blow.
        private static void SpinLast(Player wizard, Player.SkillState cast)
        {
            var type = typeof(Player.UseChaosScytheBasic);
            if (!(bool)Field(type, "atkStarted").GetValue(cast)) return;
            Field(type, "queueFinalSpin").SetValue(cast, true);
            ChaosStopwatch.Stop((int)Field(type, "atkStopwatchID").GetValue(cast));
            cast.FixedUpdate();
        }

        // Update kicks once the picture has come to the kick.
        private static void Shatter(Player wizard, Player.SkillState cast)
        {
            var type = typeof(Player.UseShatterStone);
            var rock = Field(type, "currentSS").GetValue(cast) as ShatterStone;
            if (rock == null) return;
            Field(type, "shatterComplete").SetValue(cast, true);
            rock.Shatter();
        }

        private static void Stop(Player.SkillState cast, string stopwatch) =>
            ((ChaosQuickStopwatch)Field(cast.GetType(), stopwatch).GetValue(cast)).IsRunning = false;

        // Only the signature strikes at the end, with its storm.
        private static void EndCoil(Player wizard, Player.SkillState cast)
        {
            var type = typeof(Player.UseMortalCoil);
            Field(type, "retAnimPlayed").SetValue(cast, true);
            if (cast.isUltimate) Method(type, "CreateChaosStorm").Invoke(cast, null);
        }

        private static void Swirl(Player wizard, Player.SkillState cast)
        {
            var type = typeof(Player.UseFlameSwirl);
            if ((bool)Field(type, "swirlCompleted").GetValue(cast)) return;
            Method(type, "StartFlameSwirl").Invoke(cast, null);
            Field(type, "counter").SetValue(cast, (int)Field(type, "counter").GetValue(cast) + 1); // the next one goes the other way
        }

        /// <summary>Its first swirl, which is the cast itself: the game's Update makes it and says that the work is done.</summary>
        internal static void FirstSwirl(Player.UseFlameSwirl cast)
        {
            Swirl(cast.parent, cast);
            cast.ExecuteSkill();
        }

        private const int MostBlows = 8; // the signature has five, and one step more ends them

        // Each blow of the signature leaves a burst. A copy that went straight to the last blow showed that one, which the host's had not come to, and not those before it.
        /// <summary>Guest: the host's wizard has come to the end of this cast by itself, long ago, and the copy here, which ends now, has not struck yet. Only a blow or the next press of its
        /// player said so before, and the last strike of a Blazing Blitz hurt a wizard on whose screen it never was (landing-cut-versus 2026-12-31_19-30-22, 65.7 s).
        /// How many swirls a Flame Swirl had made nobody says.</summary>
        internal static void StrikeBeforeTheEnd(Player wizard, int skill)
        {
            if (!(wizard.fsm.currentState is Player.SkillState cast) || !(KindOf(cast) is Kind kind) || !kind.Knows) return;
            StrikeOwed(wizard, skill, () => kind.Struck ? !kind.HasStruck(cast) : LateShots.SentBy(cast) == 0);
        }

        private static void BlowByBlow(Player.SkillState cast, Func<bool> isBehind)
        {
            var type = typeof(Player.UseBlazingBlitz);
            bool Is(string field) => (bool)Field(type, field).GetValue(cast);
            if (!cast.isUltimate || !Is("targetHit") || !Is("targetIsAlive")) return;
            Field(type, "finishedDashing").SetValue(cast, true);
            for (int i = 0; i < MostBlows && !Is("comboFinished") && isBehind(); i++)
            {
                StepShots.IsDueNow((int)Field(type, "comboStopwatchID").GetValue(cast));
                cast.FixedUpdate();
            }
        }

        private static void EndBlitz(Player wizard, Player.SkillState cast)
        {
            var type = typeof(Player.UseBlazingBlitz);
            if (!(bool)Field(type, "targetHit").GetValue(cast) || !(bool)Field(type, "targetIsAlive").GetValue(cast)) return;
            Field(type, "finishedDashing").SetValue(cast, true);
            Field(type, "comboFinished").SetValue(cast, true);
            ChaosStopwatch.Stop((int)Field(type, "comboStopwatchID").GetValue(cast));
            cast.Update();
        }

        private static void EndWolf(Player wizard, Player.SkillState cast)
        {
            var type = typeof(Player.UseFlameWolf);
            if (!(bool)Field(type, "targetHit").GetValue(cast)) return;
            // An empowered one bursts twice.
            for (int i = 0; i < 2 && !(bool)Field(type, "atkCompleted").GetValue(cast); i++)
            {
                ChaosStopwatch.Stop((int)Field(type, "atkStopwatchID").GetValue(cast));
                cast.Update();
            }
        }

        /// <summary>
        /// Guest: this cast had done its work on the host, and here it is about to (WizardHitSync.FinishCast). These do it in several steps,
        /// each when the one before is over: asked for the work too early, they do nothing.
        /// </summary>
        internal static void MakeReady(Player.SkillState cast)
        {
            var type = cast.GetType();
            if (cast is Player.UseVineJump)
            {
                // The vine comes back, with its second blow, and names the place of the leap.
                if ((bool)Field(type, "atkCompleted").GetValue(cast)) return;
                var vine = Field(type, "currentVJ").GetValue(cast) as VineJumpWhip;
                if (vine == null) return;
                if (!(bool)Field(typeof(VineJumpWhip), "spawnCompleted").GetValue(vine)) Method(typeof(VineJumpWhip), "SpawnComplete").Invoke(vine, null);
                ChaosStopwatch.Stop((int)Field(typeof(VineJumpWhip), "delayStopwatchID").GetValue(vine));
                Method(typeof(VineJumpWhip), "FixedUpdate").Invoke(vine, null);
            }
            else if (cast is Player.UseTornadoKick) cast.Update(); // its first one makes the whirl; the kick waits for a clock that has just begun
            else if (cast is Player.UseShieldCharge)
            {
                foreach (string done in new[] { "dashStarted", "dashCompleted", "explodeStarted" }) Field(type, done).SetValue(cast, true);
                foreach (string wait in new[] { "formStopwatch", "explodeStopwatch" }) Stop(cast, wait);
            }
            else if (cast is Player.SummonTumbleFistState || cast is Player.UseLightningFist || cast is Player.UseBlazingCombo || cast is Player.UseChaosBall && cast.isUltimate) StepShots.AtOnce(cast, () => CallAfterCall(cast));
            else if (cast is Player.UseEarthRebound)
            {
                // One rock after the other, then the leap.
                int rocks = (int)Field(type, "maxComboCount").GetValue(cast);
                for (int i = 0; i < 2 * rocks && !IsLastStep(cast, type, rocks); i++)
                {
                    Stop(cast, "attackStopwatch");
                    cast.ExecuteSkill();
                }
                Stop(cast, "attackStopwatch");
            }
        }

        private const int MostCalls = 12; // a Blazing Combo needs the most: its first step, a fist each time, and the end

        // These do their work in several calls of ExecuteSkill too, each after a picture or a clock: the great fist at the end of a Tumble Fist, the blow of a Lightning Fist, the second ball of the
        // signature of Chaos Ball, and the fists of a Blazing Combo. One call more did nothing of it.
        private static void CallAfterCall(Player.SkillState cast)
        {
            var type = cast.GetType();
            if (cast is Player.SummonTumbleFistState || cast is Player.UseLightningFist) cast.animExecTime = 0f; // these two only ask whether the picture is there
            for (int i = 0; i < MostCalls && !cast.skillExecuted; i++)
            {
                if (cast is Player.SummonTumbleFistState && Field(type, "currentTF").GetValue(cast) is TumbleFist small && small != null) small.attackCompleted = true;
                else if (cast is Player.UseBlazingCombo) Stop(cast, "delayStopwatch");
                else if (cast is Player.UseChaosBall) ChaosStopwatch.Stop((int)Field(type, "ultStopwatchID").GetValue(cast));
                cast.ExecuteSkill();
            }
        }

        private static bool IsLastStep(Player.SkillState cast, Type type, int rocks) =>
            cast.skillExecuted || (bool)Field(type, "atkPrimed").GetValue(cast) && (int)Field(type, "comboCounter").GetValue(cast) >= rocks;

        /// <summary>
        /// Guest: a blow that ends one of these takes away what it made: the ball of a Water Dash, the last dart or spinner. Where the host's
        /// wizard was hit right after the end, the copy here can still be in the last moments of it: it ends first, and the blow comes then.
        /// </summary>
        internal static bool KeepsOnlyAtItsEnd(Player wizard) => wizard.fsm.currentState is Player.WaterDash
            || (wizard.fsm.currentState is Player.AirSpinBasic || wizard.fsm.currentState is Player.AirDartBasic) && SwingWays.HasActed((Player.SkillState)wizard.fsm.currentState);

        internal static void EndFirst(Player wizard)
        {
            string what = wizard.fsm.currentStateName;
            if (wizard.fsm.currentState is Player.WaterDash dash) dash.ExitTransition(); // as the game ends it
            else wizard.fsm.ChangeState(wizard.fsm.defaultStateName, false);
            ThrottledLog.Info("cast-over", $"[WizardHit] slot {wizard.playerID}: its {what} was over on the host before the hit; ended here too");
        }
    }
}
