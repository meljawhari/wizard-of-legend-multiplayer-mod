using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // A cast that the host refused can leave something running on a guest's screen, which keeps the next press of that arcana from
    // casting there while it casts on the host's: a buff, seekers, or a cooldown that began when the cast's own things ended
    // (refused-sweep 2026-12-28_03-29-11, 13 arcana).
    [ModFeature]
    internal static class RefusedCasts
    {
        private const float CostSec = 1f; // a buff ends in the next frame, the orbitals' wait in some steps of 0.15 s

        private struct Free
        {
            internal Player Wizard;
            internal Player.SkillState Arcana;
            internal int Skill;
            internal ushort Press;
            internal float Until;
        }

        private static readonly List<Free> _free = new List<Free>();

        private static readonly AccessTools.FieldRef<Player.UseBuffSkill, ChaosQuickStopwatch> BuffTime =
            AccessTools.FieldRefAccess<Player.UseBuffSkill, ChaosQuickStopwatch>("durationStopwatch");
        private static readonly AccessTools.FieldRef<Player.UseAeroRing, ChaosQuickStopwatch> RingTime =
            AccessTools.FieldRefAccess<Player.UseAeroRing, ChaosQuickStopwatch>("durationStopwatch");
        /// <summary>The clock of how long this arcana makes its wizard stronger, if it is one that does.</summary>
        internal static int? BuffClock(Player.SkillState arcana) =>
            arcana is Player.UseBuffSkill buff ? BuffTime(buff)?.ID : arcana is Player.UseAeroRing ring ? RingTime(ring)?.ID : null;

        private static readonly AccessTools.FieldRef<Player.UseBuffSkill, float> BuffLasts =
            AccessTools.FieldRefAccess<Player.UseBuffSkill, float>("buffDuration");
        private static readonly System.Reflection.MethodInfo ActivateBuff = AccessTools.DeclaredMethod(typeof(Player.UseBuffSkill), "ActivateBuff");

        private static readonly System.Reflection.MethodInfo ActivateRing = AccessTools.DeclaredMethod(typeof(Player.UseAeroRing), "ActivateBuff");

        /// <summary>How long this arcana makes its wizard stronger yet (s); 0 = it does not. The swords and the ring around the wizard: StandingThings.</summary>
        internal static float BuffLeft(Player.SkillState? arcana)
        {
            if (arcana is Player.UseBuffSkill buff && !buff.buffIsActive) return 0f;
            int? clock = arcana != null ? BuffClock(arcana) : null;
            return clock is int id && !ChaosStopwatch.Check(id) ? ChaosStopwatch.GetRemainingTime(id) : 0f;
        }

        /// <summary>Guest that has just come: this wizard's buff runs on the host, and does so here from now on, in the game's own way but without its cast.</summary>
        internal static bool GoOn(Player wizard, Player.SkillState? arcana, float sec)
        {
            if (sec <= 0f || !wizard.isActiveAndEnabled) return false;
            if (arcana is Player.UseAeroRing ring && !RingTime(ring).IsRunning)
            {
                wizard.StartCoroutine((System.Collections.IEnumerator)ActivateRing.Invoke(ring, null)); // begins its clock at once
                ChaosStopwatch.Refresh(RingTime(ring).ID, sec);
                return true;
            }
            if (!(arcana is Player.UseBuffSkill buff) || buff.buffIsActive) return false;
            BuffLasts(buff) = sec; // an Overcharge aura shines for so long. The next cast sets both to the usual time.
            BuffTime(buff).SetDelay(sec, false, false);
            wizard.StartCoroutine((System.Collections.IEnumerator)ActivateBuff.Invoke(buff, null));
            return true;
        }

        private static readonly AccessTools.FieldRef<Player.UseChaosWeapons, ChaosWeapon[]> Weapons =
            AccessTools.FieldRefAccess<Player.UseChaosWeapons, ChaosWeapon[]>("cwArray");
        private static readonly AccessTools.FieldRef<Player.UseSeekers, List<Seeker>> Seekers =
            AccessTools.FieldRefAccess<Player.UseSeekers, List<Seeker>>("seekerList");

        /// <summary>Those of this wizard that are out.</summary>
        internal static List<Seeker>? SeekersOf(Player.UseSeekers arcana) => Seekers(arcana);

        private static readonly AccessTools.FieldRef<Player.SummonDecoyDash, bool> Hidden =
            AccessTools.FieldRefAccess<Player.SummonDecoyDash, bool>("isStealthed");
        private static readonly AccessTools.FieldRef<Player.SummonDecoyDash, int> HiddenTime =
            AccessTools.FieldRefAccess<Player.SummonDecoyDash, int>("stealthStopwatchID");
        /// <summary>The clock of how long a decoy hides its wizard.</summary>
        internal static int HiddenClock(Player.SummonDecoyDash decoy) => HiddenTime(decoy);

        // The level of each arcana before its last cast. Many set their own as they are cast, and what the host did not cast never did.
        // The arcana's own number and that of its data: Fireball and Bolt Claymore set only their own. After a signature that was 3, a refused cast brought it
        // into the data as well, and there it stayed: strength and cooldown of level 3 on the guests (moments-versus 2026-12-28_12-30-43, 210.6 s).
        private struct Levels
        {
            internal int Own;
            internal int? OfData;
        }

        private static readonly Dictionary<Player.SkillState, Levels> _levels = new Dictionary<Player.SkillState, Levels>();

        // The arcana that throw their own wizard, and what they do it with. A Heroic Leap is no BaseJumpState but flies like one. It was missing here: refused in the
        // moment of its jump, it held the own wizard three units from the host's for 0.45 s after the stun (moments-versus 2026-12-29_02-04-29, 220.1 s).
        // PatchCheck's Leaping.cs finds one that is missing.
        private static readonly Dictionary<System.Type, System.Reflection.FieldInfo> Flights = new Dictionary<System.Type, System.Reflection.FieldInfo>
        {
            { typeof(Player.BaseJumpState), AccessTools.DeclaredField(typeof(Player.BaseJumpState), "parentThrow") },
            { typeof(Player.UseHeroicLeap), AccessTools.DeclaredField(typeof(Player.UseHeroicLeap), "parentThrow") },
        };

        /// <summary>The flight that this arcana's wizard is on; null: none.</summary>
        internal static ThrownItem? FlightOf(Player.SkillState? arcana)
        {
            for (var type = arcana?.GetType(); type != null; type = type.BaseType)
                if (Flights.TryGetValue(type, out var field))
                    return field.GetValue(arcana) is ThrownItem flight && flight != null && flight.throwInitiated && !flight.throwComplete ? flight : null;
            return null;
        }

        private static void Init(BepInEx.Configuration.ConfigFile cfg) => Pump.Add(98, "cost of refused casts", KeepFree);

        // Before the state is entered: there the level is set.
        private static void Patch(Harmony h)
        {
            h.Patch(AccessTools.Method(typeof(FSM), "ChangeState"), prefix: new HarmonyMethod(typeof(RefusedCasts), nameof(Entering)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.UseAquaCooling), "LowerEquippedCDs"),
                prefix: new HarmonyMethod(typeof(RefusedCasts), nameof(BeforeItCools)), postfix: new HarmonyMethod(typeof(RefusedCasts), nameof(HasCooled)));
            foreach (var steps in new[] { StepsOf(typeof(Player.UseBuffSkill)), StepsOf(typeof(Player.UseAeroRing)) })
                h.Patch(steps, prefix: new HarmonyMethod(typeof(RefusedCasts), nameof(BuffGoesOn)), finalizer: new HarmonyMethod(typeof(RefusedCasts), nameof(BuffWentOn)));
        }

        // The upgraded Aqua Cooling takes 1.75 s off all that rests, in the moment in which it begins. If the host's wizard was hit before that, the arcana on a guest's screen were ready so
        // much too soon, and the host refuses such a press. Found by reading, as moments-random-fight 2026-12-30_20-34-44 had stopped a cooling. What it took goes back with the buff.
        private sealed class TakenOff
        {
            internal Player.UseAquaCooling By = null!;
            internal Player.SkillState Arcana = null!;
            internal float Sec, At;
        }

        private static readonly List<TakenOff> _off = new List<TakenOff>();

        private static IEnumerable<Player.SkillState> Cooled(Player wizard)
        {
            foreach (var arcana in wizard.assignedSkills)
                if (arcana != null && arcana.cooldownRef != null) yield return arcana;
            if (wizard.stockSkill != null && wizard.stockSkill.cooldownRef != null) yield return wizard.stockSkill;
        }

        private static void BeforeItCools(Player.UseAquaCooling __instance)
        {
            if (!NetManager.IsConnected || NetManager.IsHost) return;
            // It begins, or this wizard's last one is long over.
            if (!BuffTime(__instance).IsRunning) _off.RemoveAll(one => ReferenceEquals(one.By, __instance));
            foreach (var arcana in Cooled(__instance.parent))
                if (arcana.cooldownRef.RemainingTime > 0f) _off.Add(new TakenOff { By = __instance, Arcana = arcana, Sec = arcana.cooldownRef.RemainingTime, At = -1f });
        }

        private static void HasCooled(Player.UseAquaCooling __instance)
        {
            foreach (var one in _off)
            {
                if (one.At >= 0f || !ReferenceEquals(one.By, __instance)) continue;
                one.Sec -= Mathf.Max(0f, one.Arcana.cooldownRef.RemainingTime);
                one.At = Time.time;
            }
        }

        private static void GiveBack(Player.UseAquaCooling cooling)
        {
            foreach (var one in _off)
            {
                if (!ReferenceEquals(one.By, cooling)) continue;
                var cooldown = one.Arcana.cooldownRef;
                if (cooldown.RemainingTime > 0f) cooldown.ReduceRemainingTime(-one.Sec);
                else if (cooldown.Ready && !one.Arcana.isChargeSkill && one.Sec - (Time.time - one.At) is float left && left > 0f)
                {
                    // It was ready with that. As ArcanaRest does it.
                    cooldown.remainingTimeStopwatchID = ChaosStopwatch.Begin(left, false, 0f, 0, 0);
                    cooldown.IsCharging = true;
                }
            }
            _off.RemoveAll(one => ReferenceEquals(one.By, cooling));
        }

        // The end of a buff has its own puff, splash or sound. The host's wizard never had this one, so here it ends without.
        private static readonly List<Player.SkillState> _endQuietly = new List<Player.SkillState>();
        /// <summary>The wizard whose buff ends right now although the host's never had it, or -1.</summary>
        internal static int EndsUnseen { get; private set; } = -1;

        private static System.Type StepType(System.Type arcana) =>
            arcana.GetNestedTypes(AccessTools.all).Single(type => type.Name.StartsWith("<ActivateBuff>", System.StringComparison.Ordinal));
        private static System.Reflection.MethodInfo StepsOf(System.Type arcana) => AccessTools.DeclaredMethod(StepType(arcana), "MoveNext");

        private static void BuffGoesOn(object __instance)
        {
            if (_endQuietly.Count == 0 || !(AccessTools.Field(__instance.GetType(), "$this").GetValue(__instance) is Player.SkillState arcana) || !_endQuietly.Remove(arcana)) return;
            EndsUnseen = arcana.parent.playerID;
        }

        private static void BuffWentOn() => EndsUnseen = -1;

        private static void Entering(FSM __instance, string __0)
        {
            if (!NetManager.IsConnected || NetManager.IsHost || __0 == null) return;
            var wizards = GameController.playerScripts;
            if (wizards == null) return;
            foreach (var wizard in wizards)
                if (wizard != null && ReferenceEquals(wizard.fsm, __instance))
                {
                    if (wizard.skillsDict != null && wizard.skillsDict.TryGetValue(__0, out var arcana) && arcana != null)
                        _levels[arcana] = new Levels { Own = arcana.currentLevel, OfData = arcana.skillData?.currentLevel };
                    return;
                }
        }

        private static void OnSceneLoaded(string scene)
        {
            _levels.Clear();
            _off.Clear();
            _endQuietly.Clear();
        }

        // A match in versus makes its wizards anew for each round and loads no scene (GoneThings).
        private static void ForgetGone()
        {
            GoneThings.LetGoOf(_levels);
            _off.RemoveAll(one => one.Arcana.parent == null);
            _endQuietly.RemoveAll(one => one.parent == null);
        }

        private static void OnSessionEnd()
        {
            _free.Clear();
            _off.Clear();
            _endQuietly.Clear();
            EndsUnseen = -1;
            _levels.Clear();
        }

        private static void EndFlight(Player.SkillState? arcana, Vector2 at)
        {
            if (FlightOf(arcana) is ThrownItem flight) WizardFlights.EndAt(flight, at);
        }

        /// <summary>Guest: the wizard has died on the host. A leap that it was in here would carry the body on, against the place that the host says: it
        /// flickered between the two, 1.4 units apart (moments 2026-12-28_12-33-32, leap-signature.press.death).</summary>
        internal static void EndFlight(Player wizard, Vector2 at)
        {
            foreach (var arcana in PlayerStateSync.ArcanaOf(wizard)) EndFlight(arcana, at);
        }

        /// <summary>Guest: the host's wizard did not cast with this press. Nothing to do if the wizard here did not either.</summary>
        internal static void End(Player wizard, int skill, ushort press)
        {
            var cast = AttackDice.LastCast(wizard.playerID, skill);
            if (!cast.IsKnown || cast.Press != press || skill >= wizard.assignedSkills.Length) return;
            var arcana = AttackDice.CastBy(wizard, skill, press);
            if (arcana == null) return;
            if (cast.Number == 1) WizardFacing.CastNeverWas(wizard, press);
            // Only of the first cast since the press: a later one found the level that the first had set.
            if (cast.Number == 1 && _levels.TryGetValue(arcana, out var level))
            {
                arcana.currentLevel = level.Own;
                if (level.OfData is int ofData && arcana.skillData != null) arcana.skillData.currentLevel = ofData;
            }
            if (cast.Number == 1) CastHands.NeverWas(arcana, wizard.playerID);
            if (cast.Number == 1) OldAxes.PutBack(arcana);
            // The decoy dash hides its wizard until a stopwatch has run out; the game asks for that in every frame.
            if (arcana is Player.SummonDecoyDash decoy && Hidden(decoy)) ChaosStopwatch.Stop(HiddenTime(decoy));
            // A leap flies on after the blow that cut its cast, and the own wizard was 4 units away as the stun ended (Frost Surf). The
            // game's way to cut a flight short, to where the wizard is.
            EndFlight(arcana, wizard.transform.position);
            EndBuff(arcana);
            // Seekers that are out keep the arcana from a second cast, so all of them are of this one.
            if (arcana is Player.UseSeekers seeking && Seekers(seeking) is List<Seeker> seekers)
            {
                foreach (var seeker in seekers)
                    if (seeker != null)
                    {
                        WizardHelpers.NeverWas(seeker);
                        CastThings.End(seeker);
                    }
                seekers.Clear();
            }
            if (arcana.cooldownRef == null || arcana.isChargeSkill) return; // a signature too, see OwnActionPrediction.GiveBack
            _free.Add(new Free { Wizard = wizard, Arcana = arcana, Skill = skill, Press = press, Until = Time.unscaledTime + CostSec });
        }

        /// <summary>Guest: this dash is a plain one from here on, and leaves the cooldown as the host has it.</summary>
        internal static void WasPlain(Player wizard, int skill, ushort press, int number)
        {
            if (!(wizard.assignedSkills[skill] is Player.BaseDashState dash)) return;
            if (ReferenceEquals(wizard.fsm.currentState, dash) && AttackDice.LastCast(wizard.playerID, skill).Number == number)
            {
                // Its end makes the rest of it, if it was ready: bubbles, a trap, a chain. Of Lightning Dash the end only stops the line that it draws.
                if (!(dash is Player.LightningDashState)) dash.cooldownReady = false;
                dash.prevCDWasReady = false; // for a dash out of the slide after this one
                dash.disableStartCooldown = true;
            }
            if (dash.cooldownRef != null && !dash.isChargeSkill)
                _free.Add(new Free { Wizard = wizard, Arcana = dash, Skill = skill, Press = press, Until = Time.unscaledTime + CostSec });
        }

        /// <summary>Guest: what this cast has begun for its wizard ends, for the host's never had it.</summary>
        internal static void EndBuff(Player.SkillState arcana)
        {
            if (BuffLeft(arcana) > 0f && !_endQuietly.Contains(arcana)) _endQuietly.Add(arcana);
            if (arcana is Player.UseBuffSkill buff && buff.buffIsActive)
            {
                if (buff is Player.UseAquaCooling cooling) GiveBack(cooling);
                // Its weapons would fly.
                if (buff is Player.UseChaosWeapons weapons && Weapons(weapons) is ChaosWeapon[] held)
                    for (int i = 0; i < held.Length; i++)
                    {
                        if (held[i] != null) CastThings.End(held[i]);
                        held[i] = null!;
                    }
                BuffTime(buff).IsRunning = false; // the game ends it in its own way
            }
            // Its speed lasts as long as its stopwatch runs.
            if (arcana is Player.UseAeroRing ring) RingTime(ring).IsRunning = false;
        }

        // The host's wizard never cast, so it has no cooldown to wait for.
        private static void KeepFree()
        {
            for (int i = _free.Count - 1; i >= 0; i--)
            {
                var one = _free[i];
                if (one.Wizard == null || Time.unscaledTime > one.Until
                    || AttackDice.LastCast(one.Wizard.playerID, one.Skill).Press != one.Press) _free.RemoveAt(i); // or cast again
                else if (!ReferenceEquals(one.Wizard.fsm.currentState, one.Arcana)) CastCosts.GiveBack(one.Arcana, one.Wizard.playerID, one.Skill);
            }
        }
    }
}
