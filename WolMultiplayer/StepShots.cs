using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Many arcana make one shot, axe or slash after another, each screen by its own clock. When a blow, ice, a fall or the next press cuts such a cast, a friend's
    // copy could be one or two behind the host's or its player's own screen, and those shots were never seen though the host's struck. LateShots took back what was
    // too much, and only a volley (VolleyShots) made up for what was too little. Now all of them do: the word that tells of the cut says how many there were.
    // A copy that is ahead at a press had one too many: an axe flew on one friend's screen of three, for the game makes the step and looks for the dash in one call, step first
    // (moments-random-versus 2026-12-29_21-53-22, 208.7 s). The word of the dash is here by then, and says how many steps its cast cut short (CutWord). So a step that would be one more
    // waits for a frame or two (Holds), and the dash comes instead. One that a guest's copy had made before that goes out (LateShots.TakeSurplus). What the host's copy had made before
    // stays: it is real there. To hold every step until its player's word is here would delay each such cast of a friend.
    // tools/PatchCheck/Stepping.cs fails for an arcana that asks such a clock and is neither here nor on its list with a reason.
    [ModFeature]
    internal static class StepShots
    {
        private sealed class Row
        {
            internal readonly Type State;
            internal readonly MethodInfo Step;
            internal readonly Action<Player.SkillState> Make; // calls it
            internal readonly Func<Player.SkillState, int>[] Clocks; // the numbers of its clocks; none: each call is a step
            internal Func<Player.SkillState, int>? Counter; // the steps make nothing, and this field counts them
            internal bool Begins;                 // ExecuteSkill starts the clock, and says after the last step that the work is done
            internal Action<Player.SkillState>? Ready; // what else the next step waits for
            internal bool ByPicture;              // its first step also waits until the picture has come to animExecTime

            internal Row(Type state, string step, params Func<Player.SkillState, int>[] clocks)
            {
                State = state;
                Step = AccessTools.DeclaredMethod(state, step) ?? throw new MissingMethodException(state.Name, step);
                Clocks = clocks;
                Make = step switch
                {
                    "ExecuteSkill" => cast => cast.ExecuteSkill(),
                    "FixedUpdate" => cast => cast.FixedUpdate(),
                    "Update" => cast => cast.Update(),
                    _ => throw new ArgumentException(step)
                };
            }
        }

        private static FieldInfo FieldOf(Type state, string name) => AccessTools.Field(state, name) ?? throw new MissingFieldException(state.Name, name);

        private static readonly Row[] Rows =
        {
            new Row(typeof(Player.MultiShotState), nameof(Player.MultiShotState.ExecuteSkill), cast => ((Player.MultiShotState)cast).ultStopwatchID),
            new Row(typeof(Player.SwordThrowState), nameof(Player.SwordThrowState.ExecuteSkill), cast => ((Player.SwordThrowState)cast).ultStopwatchID),
            new Row(typeof(Player.ThrowIceLance), nameof(Player.ThrowIceLance.ExecuteSkill), cast => ((Player.ThrowIceLance)cast).ultStopwatchID),
            new Row(typeof(Player.UseAeroRipple), nameof(Player.UseAeroRipple.ExecuteSkill), cast => ((Player.UseAeroRipple)cast).ultStopwatchID),
            new Row(typeof(Player.UseAquaBlitz), nameof(Player.UseAquaBlitz.ExecuteSkill), cast => ((Player.UseAquaBlitz)cast).atkStopwatchID),
            new Row(typeof(Player.UseEarthAxe), nameof(Player.UseEarthAxe.ExecuteSkill), cast => ((Player.UseEarthAxe)cast).ultStopwatchID),
            new Row(typeof(Player.UseEarthCascade), nameof(Player.UseEarthCascade.ExecuteSkill), cast => ((Player.UseEarthCascade)cast).ultStopwatchID),
            new Row(typeof(Player.UseEarthDrill), nameof(Player.UseEarthDrill.ExecuteSkill), cast => ((Player.UseEarthDrill)cast).ultStopwatchID),
            new Row(typeof(Player.UseFireBeam), nameof(Player.UseFireBeam.ExecuteSkill), cast => ((Player.UseFireBeam)cast).ultStopwatchID),
            new Row(typeof(Player.UseFireBombard), nameof(Player.UseFireBombard.ExecuteSkill), cast => ((Player.UseFireBombard)cast).atkStopwatchID),
            new Row(typeof(Player.UseFlameReturner), nameof(Player.UseFlameReturner.ExecuteSkill), cast => ((Player.UseFlameReturner)cast).shotStopwatchID),
            new Row(typeof(Player.UseFlameSlash), nameof(Player.UseFlameSlash.ExecuteSkill), cast => ((Player.UseFlameSlash)cast).ultStopwatchID),
            new Row(typeof(Player.UseSlicingBarrage), nameof(Player.UseSlicingBarrage.ExecuteSkill), cast => ((Player.UseSlicingBarrage)cast).atkStopwatchID),
            new Row(typeof(Player.UseSonicBoom), nameof(Player.UseSonicBoom.ExecuteSkill), cast => ((Player.UseSonicBoom)cast).atkStopwatchID),
            new Row(typeof(Player.UseSpikeRing), nameof(Player.UseSpikeRing.ExecuteSkill), cast => ((Player.UseSpikeRing)cast).ultStopwatchID),
            // All its blasts are there from the start, and go off in three waves.
            new Row(typeof(Player.UseWaterBlast), nameof(Player.UseWaterBlast.ExecuteSkill), cast => ((Player.UseWaterBlast)cast).waveStopwatchID) { Counter = cast => ((Player.UseWaterBlast)cast).waveCounter, ByPicture = true, Ready = AllBlasts },
            // Three punches, and with the third it leaps off. Its clock runs once and is begun anew by each of them, so for long nobody saw that it works in steps: a friend who was frozen
            // as it punched for the third time never did so on a guest's screen, and never took off (moments-4 2027-01-01_04-56-32, 45.2 s).
            new Row(typeof(Player.UseFlamePunch), nameof(Player.UseFlamePunch.ExecuteSkill), cast => ((Player.UseFlamePunch)cast).hitStopwatchID) { Counter = cast => ((Player.UseFlamePunch)cast).hitCounter },
            new Row(typeof(Player.UseAirStreakBasic), nameof(Player.UseAirStreakBasic.FixedUpdate), cast => ((Player.UseAirStreakBasic)cast).atkStopwatchID),
            new Row(typeof(Player.UseDrillFan), nameof(Player.UseDrillFan.FixedUpdate), cast => ((Player.UseDrillFan)cast).atkStopwatchID) { Begins = true },
            new Row(typeof(Player.UseFrostFan), nameof(Player.UseFrostFan.FixedUpdate), cast => ((Player.UseFrostFan)cast).shotStopwatchID) { Begins = true },
            new Row(typeof(Player.UseFrostSwing), nameof(Player.UseFrostSwing.FixedUpdate), cast => ((Player.UseFrostSwing)cast).swingStopwatchID) { Begins = true },
            new Row(typeof(Player.UseShockWhip), nameof(Player.UseShockWhip.FixedUpdate), cast => ((Player.UseShockWhip)cast).hitTimerID) { Begins = true },
            new Row(typeof(Player.AirChannelDash), nameof(Player.AirChannelDash.FixedUpdate), cast => ((Player.AirChannelDash)cast).hitStopwatchID),
            new Row(typeof(Player.BubbleDash), nameof(Player.BubbleDash.FixedUpdate), cast => ((Player.BubbleDash)cast).atkStopwatchID),
            new Row(typeof(Player.UsePentaVortex), nameof(Player.UsePentaVortex.Update), cast => ((Player.UsePentaVortex)cast).phaseOneTimerID, cast => ((Player.UsePentaVortex)cast).hitCDStopwatchID),
            // These go by their pictures.
            new Row(typeof(Player.UseDragonBreath), nameof(Player.UseDragonBreath.ExecuteSkill)) { Ready = DragonBreaths.MakeReady }, // its second step: the blast is certain
            new Row(typeof(Player.UseDragonGrade), nameof(Player.UseDragonGrade.ExecuteSkill)),
            new Row(typeof(Player.UseWhirlingAxe), nameof(Player.UseWhirlingAxe.ExecuteSkill)),
            new Row(typeof(Player.UseThunderFan), nameof(Player.UseThunderFan.ExecuteSkill)) { Ready = SecondFan },
        };

        // What these make is known to RefusedThings by its cast, and the arrows and bubbles of a dash to RefusedAttacks: here they get a number. Those of CutBefore.InSteps are counted there.
        private static readonly string[] Counted =
        {
            "UseFireBeam FireBeamArc", "UseFrostSwing CreateFrostSwing", "UseShockWhip CreateGroundShock",
            "UsePentaVortex ExecuteAirAttack", "UsePentaVortex ExecuteIceAttack", "UsePentaVortex CreateEarthExplosion", "UsePentaVortex CreateLightningBurst",
            "UsePentaVortex ExecuteFireAttack",
            "AirChannelDash SpawnArrow", "BubbleDash CreateBubbleProjectile",
            "UseHeroicLeap CreateTornado", // one as it leaps off, and one at its last blow
            "UseBlazingBlitz CreateUltBurst", // its signature: one with each blow. LateStrikes makes up for those that are missing
        };

        // Arcana of which every thing that RefusedThings knows is made in a counted method, see NumberOf.
        private static readonly Type[] Numbered =
        {
            typeof(Player.UseFireBeam), typeof(Player.UseFrostSwing), typeof(Player.UseShockWhip), typeof(Player.UsePentaVortex),
            typeof(Player.UseDragonBreath), typeof(Player.UseDragonGrade), typeof(Player.UseSlicingBarrage), typeof(Player.UseWhirlingAxe), typeof(Player.UseHeroicLeap),
        };

        // What these make as they end is none of their steps: the ring of six bubbles. The host's word of a blow comes after its wizard's end and counted them too: "10 bubbles", and a
        // guest's copy that had made three of the four on the way made up to three more before its own ring (cut-place 2026-12-29_15-07-53, 18.6 s). One that was ahead kept its
        // bubble too many. tools/PatchCheck/Stepping.cs finds those that belong here.
        private static readonly Type[] MakeAsTheyEnd = { typeof(Player.BubbleDash) };

        private const int MostSteps = 40, MostIdle = 2, MostIdleByPicture = 6;

        private static readonly Dictionary<Type, Row> _rows = Rows.ToDictionary(row => row.State);

        private static VolleyCount[] _counts = NewCounts();
        private static CastId[] _casts = new CastId[NetManager.MaxSlots];

        private static VolleyCount[] NewCounts() => Enumerable.Range(0, NetManager.MaxSlots).Select(_ => new VolleyCount()).ToArray();

        private static IEnumerable<Action> PatchParts(Harmony h)
        {
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(StepShots), name);
            foreach (var each in Rows)
            {
                var row = each;
                yield return () => h.Patch(row.Step, prefix: Own(nameof(Before)), postfix: Own(nameof(After)));
            }
            foreach (string each in Counted)
            {
                string[] words = each.Split(' ');
                yield return () => h.Patch(AccessTools.DeclaredMethod(AccessTools.Inner(typeof(Player), words[0]), words[1]) ?? throw new MissingMethodException(words[0], words[1]),
                    prefix: new HarmonyMethod(typeof(LateShots), nameof(LateShots.CountBegins)), postfix: new HarmonyMethod(typeof(LateShots), nameof(LateShots.CountOne)),
                    finalizer: new HarmonyMethod(typeof(LateShots), nameof(LateShots.CountEnds)));
            }
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(Player.SkillState), nameof(Player.SkillState.OnExit)), prefix: Own(nameof(Ends)));
            foreach (var each in MakeAsTheyEnd)
            {
                var one = each;
                yield return () => h.Patch(AccessTools.DeclaredMethod(one, nameof(Player.BubbleDash.OnExit)), prefix: new HarmonyMethod(typeof(LateShots), nameof(LateShots.EndBegins)),
                    finalizer: new HarmonyMethod(typeof(LateShots), nameof(LateShots.EndIsOver)));
            }
            yield return () => h.Patch(AccessTools.Method(typeof(FSM), nameof(FSM.ChangeState)), prefix: Own(nameof(MakesWay)));
            yield return () => h.Patch(AccessTools.DeclaredMethod(SetsUp, "MoveNext"), prefix: Own(nameof(SetsUpNow)));
        }

        // A match in versus makes its wizards anew for each round and loads no scene (GoneThings).
        private static void ForgetGone()
        {
            for (int slot = 0; slot < _settingUp.Length; slot++)
                if (_settingUp[slot] is object step && GoneThings.IsGone(step)) _settingUp[slot] = null;
        }

        private static void OnSessionEnd()
        {
            _counts = NewCounts();
            _casts = new CastId[NetManager.MaxSlots];
            Array.Clear(_owed, 0, _owed.Length);
            Array.Clear(_madeBy, 0, _madeBy.Length);
            Array.Clear(_waitsFrom, 0, _waitsFrom.Length);
            _waitsIn = new CastId[NetManager.MaxSlots];
            _heldClocks.Clear();
            Array.Clear(_settingUp, 0, _settingUp.Length);
            _stepOf = null;
            _stepFrame = _stepMakes = 0;
            _makingFor = -1;
#if DEBUG
            Array.Clear(Sent, 0, Sent.Length);
            MakesUp = false;
#endif
        }

        // A volley that a dash or the signature cuts is known by its number of steps. A basic arcana is named by its swing (SwingWays).
        private static VolleyCount? CountOf(Player.SkillState cast)
        {
            int slot = cast.parent == null ? -1 : cast.parent.playerID;
            return slot >= 0 && slot < _counts.Length && !(cast is Player.MeleeAttackState) ? _counts[slot] : null;
        }

        private static void Before(Player.SkillState __instance, out int __state)
        {
            __state = 0;
            if (!NetManager.IsConnected || __instance.parent == null || !_rows.ContainsKey(__instance.GetType())) return;
            if (CountOf(__instance) is VolleyCount count)
            {
                int slot = __instance.parent.playerID;
                var cast = LateShots.CastOf(__instance);
                if (!count.Runs || !cast.Equals(_casts[slot]))
                {
                    _casts[slot] = cast;
                    count.Begins();
                }
            }
            if (_makingFor < 0 && (IceComes(__instance) || Waits(__instance))) Holds(__instance);
            __state = 1 + Progress(__instance);
            _stepOf = __instance;
            _stepFrame = Time.frameCount;
            _stepMakes = __state;
        }

        // A blow has frozen this wizard, and the ice ends its cast at the beginning of the next picture. The word of the blow has said how many there are: one more in between was on the host only
        // (the seventh bubble of a Bubble Dash, cut-place 2027-01-01_06-45-02, 18.7 s).
        private static bool IceComes(Player.SkillState cast) => NetManager.SessionActive && cast.parent.fsm != null && cast.parent.fsm.queuedState == WizardHitSync.FrozenState;

        private static readonly int[,] _madeBy = new int[NetManager.MaxSlots, CutWord.MostSteps + 1]; // what the last cast had made after so many steps

        private const int MostFrames = 2; // a dash that does not come by then never does
        private static CastId[] _waitsIn = new CastId[NetManager.MaxSlots];
        private static readonly int[] _waitsFrom = new int[NetManager.MaxSlots];

        // Another player's wizard has made all steps of this cast that its player's own screen made, and is about to leave it, as it did there.
        private static bool Waits(Player.SkillState cast)
        {
            int slot = cast.parent.playerID;
            if (!NetManager.SessionActive || slot == NetManager.OwnSlot || CountOf(cast) == null) return false;
            var arcana = cast.parent.assignedSkills;
            int skillOf = Array.IndexOf(arcana, cast);
            bool all = false;
            for (int next = 0; next < InputState.Skills && next < arcana.Length && !all; next++)
                all = next != skillOf && arcana[next] != null && CastHands.NextHasBegun(slot, next, out byte cut) && CutWord.AllMade(cut, skillOf, MadeHere(slot, cast));
            if (!all) return false;
            var id = LateShots.CastOf(cast);
            if (!id.Equals(_waitsIn[slot]))
            {
                _waitsIn[slot] = id;
                _waitsFrom[slot] = Time.frameCount;
            }
            return Time.frameCount - _waitsFrom[slot] < MostFrames;
        }

        private struct HeldClock
        {
            public ChaosTimeValues Clock;
            public int Charges, Left;
        }
        private static readonly List<HeldClock> _heldClocks = new List<HeldClock>();

        // For this one call nothing is due, and the clock is not at its end either: the game goes on to look for the dash. Those that go by their pictures have no clock to hold.
        private static void Holds(Player.SkillState cast)
        {
            var entries = ChaosStopwatch.entries;
            foreach (var clock in _rows[cast.GetType()].Clocks)
            {
                if (!entries.TryGetValue(clock(cast), out var time) || !time.useInterval) continue;
                _heldClocks.Add(new HeldClock { Clock = time, Charges = time.charges, Left = time.intervalsRemaining });
                time.charges = 0;
                time.intervalsRemaining = Math.Max(1, time.intervalsRemaining);
            }
        }

        private static void LetGo()
        {
            foreach (var held in _heldClocks)
            {
                held.Clock.charges = held.Charges;
                held.Clock.intervalsRemaining = held.Left;
            }
            _heldClocks.Clear();
        }

        // The step that runs now: the game makes something and looks for the dash in one call, and it is counted after that.
        private static Player.SkillState? _stepOf;
        private static int _stepFrame, _stepMakes;

        private static bool IsUnread(Player.SkillState cast) => ReferenceEquals(_stepOf, cast) && _stepFrame == Time.frameCount && Progress(cast) >= _stepMakes;

        private static void After(Player.SkillState __instance, int __state)
        {
            if (__state == 0) return; // not in a session, or a test held the step back
            _stepOf = null;
            LetGo();
            int now = Progress(__instance);
            if (now < __state) return;
            if (_rows[__instance.GetType()].Counter != null) LateShots.CountOne(__instance);
            if (CountOf(__instance) is VolleyCount count)
            {
                count.Fires(Time.frameCount);
                _madeBy[__instance.parent.playerID, Math.Min(count.Newest, CutWord.MostSteps)] = now;
            }
#if DEBUG
            Sent[__instance.parent.playerID] = now;
#endif
        }

        /// <summary>A strike of LateStrikes is one of the steps, and it did not come out of the step that runs now.</summary>
        internal static void HasStruck(Player.SkillState cast)
        {
            if (!_rows.ContainsKey(cast.GetType()) || ReferenceEquals(_stepOf, cast) || !(CountOf(cast) is VolleyCount count) || !LateShots.CastOf(cast).Equals(_casts[cast.parent.playerID])) return;
            count.Fires(Time.frameCount);
            _madeBy[cast.parent.playerID, Math.Min(count.Newest, CutWord.MostSteps)] = Progress(cast);
        }

#if DEBUG
        // For steps-cut: what the last cast of a wizard that works in steps had made here at the end, and whether a step is one that is made up for.
        internal static readonly int[] Sent = new int[NetManager.MaxSlots];
        internal static bool MakesUp;

        // For steps-cut: the next step is due now, or not for another interval.
        internal static void Due(Player.SkillState cast, bool now)
        {
            var entries = ChaosStopwatch.entries;
            foreach (var clock in _rows[cast.GetType()].Clocks)
            {
                if (!entries.TryGetValue(clock(cast), out var time) || !time.useInterval) continue;
                if (!now)
                {
                    time.intervalsRemaining += time.charges;
                    time.charges = 0;
                    time.endTime = Mathf.Max(time.endTime, Time.time + time.intervalTime);
                }
                else if (VolleyCount.TakeEarly(ref time.charges, time.intervalsRemaining, ref time.endTime, time.intervalTime)) time.intervalsRemaining--;
            }
        }

        // For steps-cut: a clock that runs once is over so soon.
        internal static void EndsIn(int clock, float sec)
        {
            if ((ChaosStopwatch.entries).TryGetValue(clock, out var time)) time.endTime = Time.time + sec;
        }

        /// <summary>For landing-cut: this clock has no step left.</summary>
        internal static bool IsAtItsEnd(int clock) =>
            !(ChaosStopwatch.entries).TryGetValue(clock, out var time) || time.charges <= 0 && time.intervalsRemaining <= 0;

        internal static int StepsOf(int slot) => RunningOf(slot) is Player.SkillState cast ? MadeHere(slot, cast) : 0;

        internal static MethodInfo StepOf(string arcana) => _rows[AccessTools.Inner(typeof(Player), arcana)].Step;
#endif

        private static void Ends(Player.SkillState __instance)
        {
            if (!_rows.ContainsKey(__instance.GetType()) || !(CountOf(__instance) is VolleyCount count)) return;
            int slot = __instance.parent.playerID;
            var cast = LateShots.CastOf(__instance);
            if (!count.Runs || !cast.Equals(_casts[slot])) // cut before its first step: that is a word too
            {
                _casts[slot] = cast;
                count.Begins();
            }
            count.Ends(Time.frameCount);
        }

        private static int Progress(Player.SkillState cast) =>
            _rows.TryGetValue(cast.GetType(), out var row) && row.Counter != null ? row.Counter(cast) : LateShots.SentBy(cast);

        private static bool Runs(Player.SkillState cast) =>
            cast.parent != null && cast.parent.fsm != null && ReferenceEquals(cast.parent.fsm.currentState, cast);

        private static void SecondFan(Player.SkillState cast)
        {
            var fan = (Player.UseThunderFan)cast;
            if (fan.throwCompleted) fan.isFirstFan = false; // else it waits for the picture of the first
        }

        // The plain Water Blast sets up one blast after another, out of a coroutine, and goes off when all of them stand. The game goes on asking a coroutine that has come
        // to its end here, and is told that it is over.
        private static readonly Type SetsUp = AccessTools.Inner(typeof(Player.UseWaterBlast), "<SummonWaterBlasts>c__Iterator0") ?? throw new MissingMethodException("UseWaterBlast", "SummonWaterBlasts");
        private static readonly FieldInfo SetsUpFor = FieldOf(SetsUp, "$this");
        private static readonly System.Collections.IEnumerator?[] _settingUp = new System.Collections.IEnumerator?[NetManager.MaxSlots];
        private const int MostBlasts = 16;

        private static void SetsUpNow(System.Collections.IEnumerator __instance)
        {
            if (!NetManager.IsConnected || !(SetsUpFor.GetValue(__instance) is Player.SkillState cast) || cast.parent == null) return;
            int slot = cast.parent.playerID;
            if (slot >= 0 && slot < _settingUp.Length && slot != NetManager.OwnSlot) _settingUp[slot] = __instance;
        }

        private static void AllBlasts(Player.SkillState cast)
        {
            int slot = cast.parent.playerID;
            if (slot < 0 || slot >= _settingUp.Length || !(_settingUp[slot] is System.Collections.IEnumerator rest) || !ReferenceEquals(SetsUpFor.GetValue(rest), cast)) return;
            for (int i = 0; i < MostBlasts && !((Player.UseWaterBlast)cast).summonComplete; i++)
                if (!rest.MoveNext()) break;
        }

        // The next step at once. Its clock has one interval less to go, so that there are not more steps than the game makes.
        private static void StepOnce(Player.SkillState cast, Row row) => AtOnce(cast, () => MakeStep(cast, row));

        /// <summary>A copy does now what it still waits for: no dash ends it in the middle, and animExecTime, which act may change, is as before afterwards.</summary>
        internal static void AtOnce(Player.SkillState cast, Action act)
        {
            int before = _makingFor;
            _makingFor = cast.parent.playerID; // from here on: a Shock Whip asks for the dash as it begins, and would leave the cast, which makes the missing steps again (EarlyWork)
            float acts = cast.animExecTime;
            try
            {
                act();
            }
            finally
            {
                _makingFor = before;
                cast.animExecTime = acts;
            }
        }

        private static void MakeStep(Player.SkillState cast, Row row)
        {
            if (row.Begins) cast.ExecuteSkill();
            foreach (var clock in row.Clocks) IsDueNow(clock(cast));
            row.Ready?.Invoke(cast);
            if (row.ByPicture) cast.animExecTime = 0f;
            row.Make(cast);
        }

        /// <summary>The next step of this clock is due at once, and one less is to come.</summary>
        internal static void IsDueNow(int clock)
        {
            if (!(ChaosStopwatch.entries).TryGetValue(clock, out var time)) return;
            if (!time.useInterval) ChaosStopwatch.Stop(clock); // the pause before the last one, as that of the big lance
            else if (VolleyCount.TakeEarly(ref time.charges, time.intervalsRemaining, ref time.endTime, time.intervalTime)) time.intervalsRemaining--;
        }

        // A dash says from its first frame on that it is done.
        private static bool IsDone(Player.SkillState cast) => cast.skillExecuted && !(cast is Player.BaseDashState);

        // Step after step while that is so. False: none made anything.
        private static bool StepWhile(Player.SkillState cast, Row row, Func<bool> isBehind)
        {
            bool any = false;
            int idle = 0, mostIdle = row.Clocks.Length == 0 ? MostIdleByPicture : MostIdle;
            for (int i = 0; i < MostSteps && idle <= mostIdle && Runs(cast) && !IsDone(cast) && isBehind(); i++)
            {
                int before = Progress(cast);
#if DEBUG
                MakesUp = true;
#endif
                StepOnce(cast, row);
#if DEBUG
                MakesUp = false;
#endif
                if (Progress(cast) > before)
                {
                    idle = 0;
                    any = true;
                }
                else idle++;
            }
            return any;
        }

        /// <summary>Guest: the host's wizard had made more of this cast than the one here when something cut it.</summary>
        internal static bool CatchUp(Player wizard, int skill, Func<bool> isBehind) =>
            wizard.fsm != null && wizard.fsm.currentState is Player.SkillState cast && ReferenceEquals(cast, wizard.assignedSkills[skill])
            && _rows.TryGetValue(cast.GetType(), out var row) && StepWhile(cast, row, isBehind);

        /// <summary>Guest: the host's wizard had come to the end of this cast. False: it does not work in steps, or could not be brought to its end.</summary>
        internal static bool Finish(Player.SkillState cast)
        {
            if (cast is Player.BaseDashState || !_rows.TryGetValue(cast.GetType(), out var row)) return false;
            StepWhile(cast, row, () => true);
            return cast.skillExecuted;
        }

        /// <summary>Own wizard: how many steps the cast had made that the press of this frame cuts short, 0 = it is no such cast.</summary>
        internal static int CutByPress(int slot) => slot >= 0 && slot < _counts.Length ? _counts[slot].CutBy(Time.frameCount) : 0;

        private static int _makingFor = -1;

        /// <summary>A step is made up for: the buttons of that wizard are up as long as that takes, or the dash would end the cast in the middle of it.</summary>
        internal static bool MakesNow(int slot) => slot == _makingFor;

        internal static bool WorksInSteps(IState? state) => state is Player.SkillState cast && _rows.ContainsKey(cast.GetType());

        /// <summary>Own wizard: the cast that ended in that frame, and its steps.</summary>
        internal static byte CutWordOf(int slot, int frame) => slot >= 0 && slot < _counts.Length && _counts[slot].HasEndedIn(frame) ? CutWord.Of(_casts[slot].Skill, _counts[slot].EndedIn(frame)) : (byte)0;

        // Another player's wizard leaves its cast for the next one, which its player's own screen has named with the steps that it cut short. The missing ones are made
        // before that, whatever the button and however long it was held: some arcana ask for the dash only between two steps.
        private static void MakesWay(FSM __instance, string __0)
        {
            if (_makingFor >= 0 || !NetManager.SessionActive || !(__instance.currentState is Player.SkillState cast) || !_rows.TryGetValue(cast.GetType(), out var row)
                || cast.parent == null || cast.parent.playerID == NetManager.OwnSlot || CountOf(cast) == null) return;
            int slot = cast.parent.playerID, next = -1;
            for (int skill = 0; skill < InputState.Skills && next < 0; skill++)
                if (skill < cast.parent.assignedSkills.Length && cast.parent.assignedSkills[skill] is Player.SkillState arcana && arcana.name == __0) next = skill;
            if (next < 0 || !CastHands.NextHasBegun(slot, next, out byte cut)) return;
            int skillOf = Array.IndexOf(cast.parent.assignedSkills, cast);
            // The waves of Water Blast make nothing that could go out again.
            if (row.Counter == null && CutWord.HasMore(cut, skillOf, MadeHere(slot, cast), IsUnread(cast)))
            {
                int steps = CutWord.StepsOf(cut);
                if (LateShots.TakeSurplus(cast.parent, cast, steps == 0 ? 0 : _madeBy[slot, steps], __0))
                    ThrottledLog.Info("steps-too-many", $"[InputRelay] slot {slot}: {cast.skillID} had made only {steps} steps on its player's own screen before {__0}; the others go out here");
                return;
            }
            int missing = CutWord.Missing(cut, skillOf, MadeHere(slot, cast), IsUnread(cast));
            if (missing == 0) return;
            int until = MadeHere(slot, cast) + missing;
            if (StepWhile(cast, row, () => MadeHere(slot, cast) < until))
                ThrottledLog.Info("steps-cut-by-hold", $"[InputRelay] slot {slot}: {cast.skillID} had made {missing} steps more on its player's own screen before {__0}; made here too");
        }

        private static Player.SkillState? RunningOf(int slot)
        {
            var players = GameController.playerScripts;
            var wizard = players != null && slot >= 0 && slot < players.Length ? players[slot] : null;
            return wizard != null && wizard.fsm != null && wizard.fsm.currentState is Player.SkillState cast && !(cast is Player.MeleeAttackState)
                && _rows.ContainsKey(cast.GetType()) ? cast : null;
        }

        private static readonly int[] _owed = new int[NetManager.MaxSlots];

        /// <summary>Another player's wizard casts in steps here, and has made fewer of them than on its player's own screen. Null: it casts nothing like that.</summary>
        internal static bool? Owes(int slot, int madeThere)
        {
            if (slot == NetManager.OwnSlot || !(RunningOf(slot) is Player.SkillState cast)) return null;
            _owed[slot] = madeThere;
            return !IsDone(cast) && MadeHere(slot, cast) < madeThere;
        }

        // Before its first step the count is still that of the cast before.
        /// <summary>A cast begins under the name of one that never was, whose steps are not this one's. The button stays: the word of the cast before it is told by that (CutWordOf).</summary>
        internal static void NamedAgain(int slot, CastId cast)
        {
            if (_casts[slot].Equals(cast)) _casts[slot].Press = 0;
            if (_waitsIn[slot].Equals(cast)) _waitsIn[slot] = default(CastId);
        }

        private static int MadeHere(int slot, Player.SkillState cast) => LateShots.CastOf(cast).Equals(_casts[slot]) ? _counts[slot].Fired : 0;

        /// <summary>Makes what Owes has found missing. False: it casts nothing in steps.</summary>
        internal static bool MakeOwed(int slot)
        {
            if (slot == NetManager.OwnSlot || !(RunningOf(slot) is Player.SkillState cast)) return false;
            if (StepWhile(cast, _rows[cast.GetType()], () => MadeHere(slot, cast) < _owed[slot]))
                ThrottledLog.Info("steps-owed", $"[InputRelay] slot {slot}: {cast.skillID} had made {_owed[slot]} steps on its player's own screen before the next cast; made here too");
            return true;
        }

        internal static bool IsNumbered(Player.SkillState? arcana) => arcana != null && Array.IndexOf(Numbered, arcana.GetType()) >= 0;

        /// <summary>The number of what this arcana makes right now, from 1; 0 = it has none. A thing is counted once its method is through. A beam of Fire Beam comes out of
        /// the first step of a coroutine, which the game runs at once, and the coroutine itself is what was counted: just before.</summary>
        internal static int NumberOf(Player.SkillState arcana) =>
            !IsNumbered(arcana) ? 0 : LateShots.SentBy(arcana) + (arcana is Player.UseFireBeam ? 0 : 1);
    }
}
