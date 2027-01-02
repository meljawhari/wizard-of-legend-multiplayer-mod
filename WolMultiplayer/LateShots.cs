using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Diagnostics;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The host's wizard falls, and until a guest hears of it the wizard there goes on firing: the own one for a round trip, a
    // copy for as long as the news takes. Such a shot hits nobody, but it was seen flying through its target. With
    // the news of the fall it goes out, as at the end of its flight. Nothing waits for that news.
    // The same when a blow only stuns or freezes the host's wizard in the middle of a cast: the news of the blow says which cast it
    // was and how many shots that had made (WizardHit). Those beyond go out, and a volley that is behind here fires what it owes.
    // A fall into a pit ends a cast too, on a guest's screen up to a quarter of a second later: PlayerState says the same while
    // the wizard falls (PlayerRow.FallCut). And while it lies dead: the blow that killed it names no cast, and what the charges and the
    // inputs tell (UnfiredShots.NotOnTheHost) knew nothing of a basic arcana whose press the host's had met. An air spinner went round its dead wizard
    // for a second and struck others, on every guest's screen alone (versus-match 2026-12-28_05-10-35, 174.2 and 311.4 s). A grab ends none: it only moves the wizard, unless its blow stuns.
    // A room that locks pulls the wizards in and ends their casts just so: a third arc flew on both guests' screens alone (playthrough-air 2026-12-28_07-58-39, 113.0 s).
    // Things that are no projectile, like a thrown axe, count with the shots (CastThings).
    // Some relics add a shot of their own when a basic arcana strikes (OnBasicUseItem). It is no shot of the cast, but there is none either where the cast
    // was cut before it struck: two fire arcs and a twister flew across the guest's screen alone (relics-duel-7 2026-12-28_03-51-27, 39.5 s).
    [ModFeature]
    internal static class LateShots
    {
        private static UnfiredShots<Projectile>[] _shots = NewShots();

        private static UnfiredShots<CastThings.Thing>[] _things = NewThings();

        private static ShotsOfCast[] _made = NewCounts();
        private static readonly Dictionary<Projectile, float> _firedAt = new Dictionary<Projectile, float>();
        private static readonly Dictionary<Projectile, string> _droppedInHand = new Dictionary<Projectile, string>();

        private static CutCast[] _byFall = new CutCast[NetManager.MaxSlots]; // host: the cast that the last fall or death ended
        private static PaidCasts[] _paid = NewPaid(); // guest: the same for the cooldown of one that this screen never showed
        private static CastId[] _cutBefore = new CastId[NetManager.MaxSlots]; // guest: the last one that went out whole; the news of a fall comes often
        private static CastId[] _finished = new CastId[NetManager.MaxSlots]; // guest: the one that the news of a fall or a death finished here

        private static ShotsOfCast[] NewCounts()
        {
            var all = new ShotsOfCast[NetManager.MaxSlots];
            for (int i = 0; i < all.Length; i++) all[i] = new ShotsOfCast();
            return all;
        }

        private static UnfiredShots<Projectile>[] NewShots()
        {
            var all = new UnfiredShots<Projectile>[NetManager.MaxSlots];
            for (int i = 0; i < all.Length; i++) all[i] = new UnfiredShots<Projectile>();
            return all;
        }

        private static UnfiredShots<CastThings.Thing>[] NewThings()
        {
            var all = new UnfiredShots<CastThings.Thing>[NetManager.MaxSlots];
            for (int i = 0; i < all.Length; i++) all[i] = new UnfiredShots<CastThings.Thing>();
            return all;
        }

        private static IEnumerable<Action> PatchParts(Harmony h)
        {
            GoneThings.Sweep(_droppedInHand, (shot, _) => shot == null);
            GoneThings.Sweep(_firedAt, (shot, _) => shot == null);
            foreach (var part in CastThings.Watch(h, new HarmonyMethod(typeof(LateShots), nameof(ThingMade)))) yield return part;
            foreach (var part in CutBefore.Watch(h, new HarmonyMethod(typeof(LateShots), nameof(CountBegins)),
                         new HarmonyMethod(typeof(LateShots), nameof(CountOne)), new HarmonyMethod(typeof(LateShots), nameof(CountEnds)))) yield return part;
            yield return () => PatchShots(h);
            foreach (var each in RelicsOnBasic)
            {
                var relic = each;
                yield return () => h.Patch(AccessTools.DeclaredMethod(relic, nameof(OnBasicAirTwisterItem.CreateItemEffect)),
                    prefix: new HarmonyMethod(typeof(LateShots), nameof(RelicBegins)), finalizer: new HarmonyMethod(typeof(LateShots), nameof(RelicEnds)));
            }
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(Player.UseEarthEnhance), nameof(Player.UseEarthEnhance.OnSkillUse)),
                prefix: new HarmonyMethod(typeof(LateShots), nameof(EarthBegins)), finalizer: new HarmonyMethod(typeof(LateShots), nameof(EarthEnds)));
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(ReduceCDWithBasicFinalHit), nameof(ReduceCDWithBasicFinalHit.OnSkillExit)), prefix: new HarmonyMethod(typeof(LateShots), nameof(CountsHere)));
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(Projectile), nameof(Projectile.CreateProjectile)), postfix: new HarmonyMethod(typeof(LateShots), nameof(ShotMade)));
        }

        private static void PatchShots(Harmony h)
        {
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.ProjectileAttackState), nameof(Player.ProjectileAttackState.CreateProjectile)),
                postfix: new HarmonyMethod(typeof(LateShots), nameof(Created)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.ShootFireball), nameof(Player.ShootFireball.OnExit)),
                prefix: new HarmonyMethod(typeof(LateShots), nameof(Drops)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.UseWhirlpool), nameof(Player.UseWhirlpool.OnExit)),
                prefix: new HarmonyMethod(typeof(LateShots), nameof(DropsWater)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.PlayerFallState), nameof(Player.PlayerFallState.OnEnter)),
                prefix: new HarmonyMethod(typeof(LateShots), nameof(Falls)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.DeadState), nameof(Player.DeadState.OnEnter)),
                prefix: new HarmonyMethod(typeof(LateShots), nameof(Dies)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.PlayerTeleToLocState), nameof(Player.PlayerTeleToLocState.OnEnter)),
                prefix: new HarmonyMethod(typeof(LateShots), nameof(IsPulled)));
        }

        private static readonly Type[] RelicsOnBasic =
        {
            typeof(OnBasicAirTwisterItem), typeof(OnBasicEarthDrillItem), typeof(OnBasicFireArcItem), typeof(OnBasicLightningStrikeItem), typeof(OnBasicWaterShotItem)
        };

        private static Player.MeleeAttackState? _relicFor; // guest: the strike to which a relic adds something right now

        private static void RelicBegins(Player.MeleeAttackState __0) => _relicFor = NetManager.IsConnected && !NetManager.IsHost ? __0 : null;

        private static void RelicEnds() => _relicFor = null;

        /// <summary>Guest: what is made right now under the name of this arcana is none of its casts': a relic adds it to a strike (OnBasicFireArcItem, OnBasicAirTwisterItem), or Dragon Grade sends
        /// the dragon or the arcs of another arcana.</summary>
        internal static bool LendsAName(string? arcana) => _relicFor != null || _counting != null && _counting.skillID != arcana;

        // Earth Enhance throws a rock as each basic cast begins and one as it ends. They bear the name of Earth Enhance, whose own press the host knows, so they stayed when the basic cast went out that
        // the host's never began. The blow ends that cast here only after it was taken back: at that end nothing comes any more, neither the rock nor the shorter cooldowns of ReduceCDWithBasicFinalHit.
        private static Player.SkillState? _rockFor;

        private static bool EarthBegins(Player.SkillState __0)
        {
            if (!NetManager.IsConnected) return true;
            if (!CountsHere(__0)) return false;
            _rockFor = __0;
            return true;
        }

        // False: this cast ends, and has been taken back.
        private static bool CountsHere(Player.SkillState? __0)
        {
            if (!NetManager.IsConnected || NetManager.IsHost || __0?.parent == null) return true;
            var cast = CastOf(__0);
            int slot = __0.parent.playerID;
            return !cast.IsKnown || slot < 0 || slot >= _neverBegun.Length || !cast.Equals(_neverBegun[slot]) && !cast.Equals(_uncast[slot]);
        }

        private static void EarthEnds() => _rockFor = null;

        /// <summary>The strike with which Earth Enhance throws a rock right now, on every screen. The rock has the dice of that strike: counted by Earth Enhance, the rock of a strike that the host's
        /// wizard never began moved every later one to another place on that screen (weapons-back-unbegun-versus 2026-12-30_16-50-16, 1.8 units).</summary>
        internal static Player.SkillState? RockFor => _rockFor;

        // The slashes of Slicing Barrage and the arcs and dragons of Dragon Grade are shots that no field of the cast names. They have the number of their step.
        private static Player.SkillState? _counting; // guest: the arcana that makes one of its steps right now (CutBefore.InSteps)

        internal static void CountBegins(Player.SkillState __instance)
        {
            if (NetManager.IsConnected && !NetManager.IsHost) _counting = __instance;
        }

        internal static void CountEnds() => _counting = null;

        private static Player.SkillState? _atItsEnd; // it makes right now what it leaves as it ends (StepShots.MakeAsTheyEnd)

        internal static void EndBegins(Player.SkillState __instance)
        {
            if (NetManager.IsConnected) _atItsEnd = __instance;
        }

        internal static void EndIsOver() => _atItsEnd = null;

        internal static bool IsAtItsEnd(object cast) => _atItsEnd != null && ReferenceEquals(_atItsEnd, cast);

        private static void ShotMade(Projectile? __result)
        {
            if (__result == null) return;
            if (_rockFor != null)
            {
                if (!NetManager.IsHost) NoteShot(__result, _rockFor, UnfiredShots<Projectile>.AsItBegan);
            }
            else if (_relicFor != null) NoteShot(__result, _relicFor, UnfiredShots<Projectile>.OfARelic);
            else if (_counting != null && !RefusedThings.IsOfARow(__result.GetType())) NoteShot(__result, _counting, ReferenceEquals(_atItsEnd, _counting) ? UnfiredShots<Projectile>.OfItsEnd : SentBy(_counting));
        }

        private static void NoteShot(Projectile __result, Player.SkillState arcana, int index)
        {
            var wizard = arcana.parent;
            if (wizard == null || wizard.playerID < 0 || wizard.playerID >= _shots.Length) return;
            int slot = wizard.playerID, skill = Array.IndexOf(wizard.assignedSkills, arcana);
            if (skill < 0 || skill >= InputState.Skills) return;
            if (SyncRecorder.On) _firedAt[__result] = Time.unscaledTime;
            _shots[slot].Fired(__result, skill, -1, slot == NetManager.OwnSlot ? NetManager.LastInputSeq : NetManager.MetInput(slot),
                NetManager.LastPress(slot, skill), Time.unscaledTime, AttackDice.LastCast(slot, skill), index);
        }

        private static UncastBasics[] _basics = NewBasics();
        private static UncastBasics[] NewBasics() => Enumerable.Range(0, NetManager.MaxSlots).Select(_ => new UncastBasics()).ToArray();

        /// <summary>Guest: a cast begins under the name of one that never was. What was noted of that one is not about this.</summary>
        internal static void NamedAgain(int slot, CastId cast)
        {
            foreach (var one in new[] { _finished, _cutBefore, _neverBegun, _uncast, _named })
                if (one[slot].Equals(cast)) one[slot] = default(CastId);
            if (_made[slot].MadeBy(cast) > 0) _made[slot] = new ShotsOfCast();
        }

        internal static void BasicBegins(int slot) => _basics[slot].Begins();
        internal static byte BasicsBegun(int slot) => slot >= 0 && slot < _basics.Length ? _basics[slot].Begun : (byte)0;

        /// <summary>Guest, the own wizard: how many of its last basic casts the host's never began, as a blow found it.</summary>
        internal static int UncastBasicsAt(WizardHit hit) => _basics[hit.Slot].Blow(hit.Basics, AttackDice.BegunAt(0), hit.Met);

        /// <summary>Guest, the own wizard: what its last basic casts threw goes out. What it still holds the game drops with the blow.</summary>
        internal static void TakeUncastBasics(Player wizard, int casts)
        {
            int slot = wizard.playerID;
            var last = AttackDice.LastCast(slot, 0);
            var held = HeldShots.Of(wizard.fsm.currentState as Player.SkillState, "Hurt");
            if (casts > 0) _uncast[slot] = last;
            for (int back = 0; back < casts && last.Number > back; back++)
            {
                var shots = _shots[slot].OfPress(0, last.Press, Time.unscaledTime, false, last.Number - back);
                var things = _things[slot].OfPress(0, last.Press, Time.unscaledTime, false, last.Number - back);
                Plugin.Log.LogInfo($"[Shots] P{slot}: the host's wizard never began cast {last.Number - back} of press {last.Press} of the basic arcana: {shots.Count} shots and {things.Count} things of it are known, "
                    + $"{shots.FindAll(shot => held.Contains(shot)).Count} of them in the hand, which the stun ends");
                GoOut(wizard, shots.FindAll(shot => !held.Contains(shot)), "never cast it");
                GoOut(slot, things.FindAll(thing => !(thing.It is Projectile shot && held.Contains(shot))), "never cast it");
                var cast = new CastId { Skill = 0, Press = last.Press, Number = (byte)(last.Number - back) };
                TakeStroke(slot, cast);
                ArcanaMemory.NeverBegan(slot, cast);
                RefusedSounds.TakeBack(slot, 0, last.Press, false, last.Number - back);
                WeaponsBack.Refused(wizard, 0, last.Press, false, last.Number - back);
                SpeedPerRest.NeverWas(wizard, 0, last.Press, false, last.Number - back);
                StatusesBack.NeverWas(wizard, 0, last.Press, false, last.Number - back);
                CastRestSync.NeverWas(wizard, 0, last.Press, false, last.Number - back);
                RefusedCounts.NeverWas(slot, new CastId { Skill = 0, Press = last.Press, Number = (byte)(last.Number - back) });
            }
        }

        private static void OnSessionEnd()
        {
            _basics = NewBasics();
            _shots = NewShots();
            _things = NewThings();
            _made = NewCounts();
            _byFall = new CutCast[NetManager.MaxSlots];
            _finished = new CastId[NetManager.MaxSlots];
            _cutBefore = new CastId[NetManager.MaxSlots];
            _neverBegun = new CastId[NetManager.MaxSlots];
            _named = new CastId[NetManager.MaxSlots];
            _uncast = new CastId[NetManager.MaxSlots];
            _beganAt = new ushort[NetManager.MaxSlots, InputState.Skills];
            _paid = NewPaid();
            _relicFor = null;
            _rockFor = null;
            _counting = _atItsEnd = null;
            _firedAt.Clear();
            _droppedInHand.Clear();
        }

        private static void OnSceneLoaded(string scene)
        {
            _droppedInHand.Clear(); // those that never went out
            foreach (var basics in _basics) basics.Lose();
            // With the floor its shots are gone. A guest kept 5900 of them in 38 minutes, each with its attack (playthrough-loop 2026-12-28_10-42-21).
            Forgetting.Keys(_firedAt, shot => shot == null);
            foreach (var shots in _shots) shots.Forget(shot => shot == null);
            foreach (var things in _things) things.Forget(thing => thing.It == null);
        }

        // In versus the arena stays, and no scene is loaded: four wizards of rounds long over were still named here (memory-rounds 2026-12-30_06-29-40).
        private static void ForgetGone()
        {
            foreach (var shots in _shots) shots.ForgetOld(Time.unscaledTime);
            foreach (var things in _things) things.ForgetOld(Time.unscaledTime);
        }

#if DEBUG
        internal static readonly int[] Made = new int[NetManager.MaxSlots], TakenBack = new int[NetManager.MaxSlots]; // for fallen-press
        internal static int StillFlying; // must stay 0
        internal static int RocksTakenBack; // for weapons-back-unbegun
        internal static readonly int[] ThingsMade = new int[NetManager.MaxSlots], ThingsTakenBack = new int[NetManager.MaxSlots]; // for cast-cut
        private static int _withAPuff;
        internal static readonly int[] BrokenInFlight = new int[NetManager.MaxSlots]; // for steps-cut: of TakenBack, those that the host's blow broke in the hand, and that had left it here
#endif

        private static void Created(Player.ProjectileAttackState __instance, Projectile? __result)
        {
            var wizard = __instance.parent;
            if (!NetManager.IsConnected || __result == null || wizard == null || wizard.playerID < 0 || wizard.playerID >= _shots.Length) return;
            int slot = wizard.playerID;
#if DEBUG
            Made[slot]++;
#endif
            int skill = Array.IndexOf(wizard.assignedSkills, __instance);
            if (skill >= InputState.Skills) skill = -1;
            // A cloud of missiles goes on without the wizard, see ShotTargetSync.
            var cast = skill < 0 || ShotTargetSync.IsCloud(__instance) ? default(CastId) : AttackDice.LastCast(slot, skill);
            int index = cast.IsKnown ? HeldShots.PlaceOf(__instance, _made[slot].Next(cast)) : 0;
            if (NetManager.IsHost) return;
            RefusedLooks.CameWith(slot, __result);
            if (SyncRecorder.On) _firedAt[__result] = Time.unscaledTime;
            _droppedInHand.Remove(__result);
            // A volley has paid for this shot already.
            int left = __instance is Player.ProjectileChainAttackState && __instance.isChargeSkill ? __instance.cooldownRef.chargeCount : -1;
            _shots[slot].Fired(__result, skill, left, slot == NetManager.OwnSlot ? NetManager.LastInputSeq : NetManager.MetInput(slot),
                skill < 0 ? (ushort)0 : NetManager.LastPress(slot, skill), Time.unscaledTime, cast, index);
        }

        // As the game's OnExit goes by: a ball that was not thrown yet is dropped when a blow comes first.
        private static void Drops(Player.ShootFireball __instance)
        {
            var ball = __instance.currentFB;
            if (!__instance.skillExecuted) FallsFromTheHand(ball);
        }

        // The water that Whirlpool holds: whatever is left of it as the arcana ends is destroyed.
        private static void DropsWater(Player.UseWhirlpool __instance) => FallsFromTheHand(__instance.currentWB);

        private static void FallsFromTheHand(Projectile? ball)
        {
            if (!NetManager.IsConnected || NetManager.IsHost || ball == null) return;
            _droppedInHand[ball] = ball.name.Replace("(Clone)", "").Replace(Globals.generatedPostfix, "");
        }

        /// <summary>Guest: the game has let this ball fall from the hand and removes it at the end of the frame, without its blast.</summary>
        internal static bool IsDropped(Projectile shot) => _droppedInHand.ContainsKey(shot);

        internal static CastId CastOf(Player.SkillState arcana)
        {
            var wizard = arcana.parent;
            int skill = wizard == null ? -1 : Array.IndexOf(wizard.assignedSkills, arcana);
            return skill < 0 || skill >= InputState.Skills || wizard!.playerID < 0 || wizard.playerID >= _made.Length ? default(CastId) : AttackDice.LastCast(wizard.playerID, skill);
        }

        /// <summary>How many shots and things the present cast of this arcana has made here, without lances that wait in the hand.</summary>
        internal static int SentBy(Player.SkillState arcana)
        {
            var cast = CastOf(arcana);
            if (!cast.IsKnown) return 0;
            return _made[arcana.parent.playerID].LeftBy(cast, arcana is Player.ThrowIceLance ? HeldShots.Of(arcana, "").Count : 0);
        }

        /// <summary>Only how many: RefusedThings knows which (CutBefore, StepShots).</summary>
        internal static void CountOne(Player.SkillState __instance)
        {
            var wizard = __instance.parent;
            if (ReferenceEquals(_atItsEnd, __instance) || WhipLashes.IsMakingUp) return;
            if (!NetManager.IsConnected || wizard == null || wizard.playerID < 0 || wizard.playerID >= _made.Length) return;
            int skill = Array.IndexOf(wizard.assignedSkills, __instance);
            if (skill < 0 || skill >= InputState.Skills) return;
            var cast = AttackDice.LastCast(wizard.playerID, skill);
            if (cast.IsKnown) _made[wizard.playerID].Next(cast);
        }

        private static void ThingMade(Player.SkillState __instance, MethodBase __originalMethod)
        {
            var wizard = __instance.parent;
            if (!NetManager.IsConnected || wizard == null || wizard.playerID < 0 || wizard.playerID >= _things.Length) return;
            Note(__instance, CastThings.MadeBy(__originalMethod, __instance));
            Note(__instance, CastThings.SecondMadeBy(__originalMethod, __instance));
        }

        private static void Note(Player.SkillState arcana, Component? it)
        {
            var wizard = arcana.parent;
            int slot = wizard.playerID, skill = Array.IndexOf(wizard.assignedSkills, arcana);
            if (it == null || skill < 0 || skill >= InputState.Skills) return;
#if DEBUG
            ThingsMade[slot]++;
#endif
            var cast = AttackDice.LastCast(slot, skill);
            int index = cast.IsKnown ? _made[slot].Next(cast) : 0;
            if (NetManager.IsHost) return;
            RefusedLooks.CameWith(slot, it);
            if (it is AquaBlitzBall) RefusedThings.HandOver(slot, it); // known since it was made, and from here on by its number
            if (it is Projectile shot)
            {
                if (SyncRecorder.On) _firedAt[shot] = Time.unscaledTime;
                _shots[slot].Fired(shot, skill, -1, slot == NetManager.OwnSlot ? NetManager.LastInputSeq : NetManager.MetInput(slot),
                    NetManager.LastPress(slot, skill), Time.unscaledTime, cast, index);
                return;
            }
            var thing = new CastThings.Thing { It = it, Name = it.name.Replace("(Clone)", ""), Skill = arcana.skillID, At = Time.unscaledTime };
            // What it makes later is of this cast. A ball of Fire Bombard was known to nobody as it landed: its blast was booked on the newest press, and the test took
            // the blasts of a friend's bombard for those of a cast that the host had refused (moments-random 2026-12-28_22-25-18, 44.5 s of the guest in slot 2).
            RefusedAttacks.Makes(it, slot, arcana.skillID, cast);
            _things[slot].Fired(thing, skill, -1, slot == NetManager.OwnSlot ? NetManager.LastInputSeq : NetManager.MetInput(slot),
                NetManager.LastPress(slot, skill), Time.unscaledTime, cast, index);
        }

        /// <summary>This cast has struck late, see LateStrikes: that counts among what it has made, on every screen alike.</summary>
        internal static void HasStruck(Player.SkillState arcana)
        {
            var wizard = arcana.parent;
            if (!NetManager.IsConnected || wizard == null || wizard.playerID < 0 || wizard.playerID >= _made.Length) return;
            int skill = Array.IndexOf(wizard.assignedSkills, arcana);
            if (skill < 0 || skill >= InputState.Skills) return;
            var cast = AttackDice.LastCast(wizard.playerID, skill);
            if (cast.IsKnown) _made[wizard.playerID].Next(cast);
        }

        /// <summary>Guest: the host's wizard has fallen, this one is about to. met: the newest input that the host's had met.</summary>
        internal static void TakeBack(Player wizard, ushort met, bool own, Func<Player, int, int> chargesThere)
        {
            int slot = wizard.playerID;
            if (slot < 0 || slot >= _shots.Length) return;
            UnthrownBalls.Falls(wizard, met);
            GoOut(wizard, _shots[slot].NotOnTheHost(met, own, skill => chargesThere(wizard, skill), Time.unscaledTime), "had fallen before it");
            GoOut(slot, _things[slot].NotOnTheHost(met, own, skill => 0, Time.unscaledTime), "had fallen before it");
            WeaponsBack.Died(wizard, met, own);
        }

        /// <summary>
        /// Guest: the host's wizard met this press in a stun, so it never cast. Once the wizard here is out of that cast. Not the basic
        /// arcana: a button that is held makes the host's strike with the same press once it is free. later: the host cast nothing with
        /// it at all, so what the casts after the first had made goes too (NeverCast).
        /// </summary>
        internal static void TakeRefused(Player wizard, int skill, ushort press, bool later = false)
        {
            int slot = wizard.playerID;
            if (skill <= 0 || slot < 0 || slot >= _shots.Length) return;
            var cast = AttackDice.LastCast(slot, skill);
            if (cast.Press == press && (cast.Number == 1 || later)) ShotTargetSync.EndCloud(slot, cast);
            // In one run a refused fire ball flew on with no line about it (stun-edge 2026-12-28_03-37-42): this says which press was meant.
            ThrottledLog.Info("refused-press", $"[Shots] P{slot}: press {press} of skill {skill} was refused; the last cast here was press {cast.Press}");
            GoOut(wizard, _shots[slot].OfPress(skill, press, Time.unscaledTime, later), "did not cast them");
            GoOut(slot, _things[slot].OfPress(skill, press, Time.unscaledTime, later), "did not cast it");
            RefusedThings.TakeBack(slot, skill, press, later);
            RefusedAttacks.TakeBack(slot, skill, press, later);
            RefusedCasts.End(wizard, skill, press);
            RefusedThings.TakeLate(); // a leap that was cut short just now has ended, with its burst
            RefusedSounds.TakeBack(slot, skill, press, later);
#if DEBUG
            if (RefusedSounds.Left(slot, skill, press, later) is string heard) RefusedThings.AfterTheWord.Add("the sound " + heard);
#endif
            WeaponsBack.Refused(wizard, skill, press, later);
            SpeedPerRest.NeverWas(wizard, skill, press, later, 1);
            StatusesBack.NeverWas(wizard, skill, press, later, 1);
            CastRestSync.NeverWas(wizard, skill, press, later, 1);
            ArcanaMemory.Refused(slot, skill, press, later);
            RefusedCounts.NeverWas(slot, new CastId { Skill = skill, Press = press, Number = 1 }, later);
        }

        private const int MostBefore = 7; // strikes with one press while the word is on its way
        private static CastId[] _neverBegun = new CastId[NetManager.MaxSlots];
        private static CastId[] _named = new CastId[NetManager.MaxSlots]; // guest: the last basic cast that a blow cut on the host (NeverCast.WasNamed)
        private static CastId[] _uncast = new CastId[NetManager.MaxSlots]; // the last basic cast, if TakeUncastBasics took it back

        // What a cast makes that is neither a shot nor a thing of CastThings.
        private static void TakeStroke(int slot, CastId cast)
        {
            RefusedThings.TakeBack(slot, cast.Skill, cast.Press, false, cast.Number);
            RefusedAttacks.TakeBack(slot, cast.Skill, cast.Press, false, cast.Number);
        }

        /// <summary>
        /// Guest: a blow that holds the host's wizard came there before it met the press of the basic arcana that this one cast last: the host's never began it, so the word of
        /// the blow names no cast. Its air spinner flew on round the guest's (versus-match-chaos 2026-12-30_00-37-58, 95.8 s). TakeRefused leaves the basic arcana out, for a
        /// held button makes the host's wizard strike with the same press once it is free. That strike is a cast after these here, and has another number.
        /// </summary>
        internal static bool TakeNeverBegun(Player wizard, ushort met, ushort begun, CastId ended)
        {
            const int Basic = 0;
            int slot = wizard.playerID;
            if (slot < 0 || slot >= _shots.Length) return false;
            var last = AttackDice.LastCast(slot, Basic);
            bool pressIsLater = last.IsKnown && StunnedInput.PressedAfter(last.Press, met);
            if (last.Equals(_neverBegun[slot]) || NeverCast.WasNamed(last, _named[slot]) || !pressIsLater && !NeverCast.NeverBegan(last, ended, begun, _beganAt[slot, Basic], met)) return false;
            // With a press that the host's had met only the last one is certain.
            for (int number = pressIsLater ? Math.Max(1, last.Number - MostBefore) : last.Number; number <= last.Number; number++)
                TakeCast(wizard, new CastId { Skill = Basic, Press = last.Press, Number = (byte)number }, "was hit before it began to cast");
            return true;
        }

        /// <summary>
        /// Guest: the host's wizard has died, fallen or been pulled away (cut), and this one is about to. What it cast here in the last moment before that, the host's never began
        /// (NeverCast.NeverBegan). TakeBack knows it only if the host's had not met the press.
        /// </summary>
        internal static void TakeUnbegun(Player wizard, CutCast cut, string had)
        {
            int slot = wizard.playerID;
            if (slot < 0 || slot >= _shots.Length) return;
            for (int skill = 0; skill < InputState.Skills; skill++)
            {
                var last = AttackDice.LastCast(slot, skill);
                if (last.Equals(_neverBegun[slot]) || NeverCast.WasNamed(last, _named[slot]) || !NeverCast.NeverBegan(last, cut.Cast, cut.Begun, _beganAt[slot, skill], cut.Met)) continue;
                // What begins here after the host's wizard has fallen or was pulled away is told by its press. A dead one stays so until it is revived.
                if (had != "died" && (short)(last.Press - cut.Met) > 0) continue;
                Plugin.Log.LogInfo($"[Shots] P{slot}: the host's wizard had {had} at input {cut.Met}, and its last cast was with press {cut.Begun}: that with press {last.Press} never was there");
                TakeCast(wizard, last, $"had {had} before it began to cast");
            }
        }

        private static void TakeCast(Player wizard, CastId cast, string why)
        {
            int slot = wizard.playerID;
            _neverBegun[slot] = cast;
            GoOut(wizard, _shots[slot].OfPress(cast.Skill, cast.Press, Time.unscaledTime, false, cast.Number), why + " them");
            GoOut(slot, _things[slot].OfPress(cast.Skill, cast.Press, Time.unscaledTime, false, cast.Number), why + " it");
            TakeStroke(slot, cast);
            RefusedSounds.TakeBack(slot, cast.Skill, cast.Press, false, cast.Number);
            WeaponsBack.Refused(wizard, cast.Skill, cast.Press, false, cast.Number);
            ArcanaMemory.NeverBegan(slot, cast);
            SpeedPerRest.NeverWas(wizard, cast.Skill, cast.Press, false, cast.Number);
            StatusesBack.NeverWas(wizard, cast.Skill, cast.Press, false, cast.Number);
            CastRestSync.NeverWas(wizard, cast.Skill, cast.Press, false, cast.Number);
            RefusedCounts.NeverWas(slot, cast);
        }

        /// <summary>Guest: the last cast of this arcana met its cooldown on the host, or the host's wizard took another arcana with that press.</summary>
        internal static void TakeUnready(Player wizard, int skill)
        {
            var cast = AttackDice.LastCast(wizard.playerID, skill);
            if (cast.IsKnown) TakeCast(wizard, cast, "had no arcana ready for it");
        }

        private static ushort[,] _beganAt = new ushort[NetManager.MaxSlots, InputState.Skills]; // the newest input here as the last cast with that button began, 0 = none

        /// <summary>A cast begins on this screen.</summary>
        internal static void Begins(int slot, int skill)
        {
            if (slot >= 0 && slot < NetManager.MaxSlots && skill >= 0 && skill < InputState.Skills) _beganAt[slot, skill] = slot == NetManager.OwnSlot ? NetManager.LastInputSeq : NetManager.MetInput(slot);
        }

        /// <summary>Guest: this wizard goes on to its next cast, and its player's own screen had made less of the present one by then: only the first "made" shots and things of it. What it
        /// holds in its hand the game drops.</summary>
        internal static bool TakeSurplus(Player wizard, Player.SkillState arcana, int made, string next)
        {
            var cast = CastOf(arcana);
            if (!cast.IsKnown) return false;
            int slot = wizard.playerID;
            if (_made[slot].MadeBy(cast) > made) LateStrikes.TakeAhead(wizard, cast); // on the host too: what has not gone off yet has hurt nobody
            if (NetManager.IsHost) return false;
            const string Why = "was in its next cast before it";
            var held = HeldShots.Of(arcana, next);
            var shots = _shots[slot].BeyondTheCut(cast, made, Time.unscaledTime);
            var things = _things[slot].BeyondTheCut(cast, made, Time.unscaledTime);
            shots.RemoveAll(held.Contains);
            things.RemoveAll(thing => thing.It is Projectile shot && held.Contains(shot));
            GoOut(wizard, shots, Why);
            GoOut(slot, things, Why);
            if (StepShots.IsNumbered(arcana)) RefusedThings.TakeBeyond(slot, cast, made, false);
            WeaponsBack.Cut(wizard, new CutCast { Cast = cast, Made = WireFit.Byte("shots of a cast", made) }, false);
            return true;
        }

        /// <summary>Guest: the host's wizard met its cooldown with this dash (ColdDashes). What a plain dash does not have goes; the dash itself goes on.</summary>
        internal static void TakePlain(Player wizard, int skill, ushort press, int number)
        {
            int slot = wizard.playerID;
            RefusedThings.KeepOfAPlainDash(wizard, skill, new CastId { Skill = skill, Press = press, Number = (byte)number });
            GoOut(wizard, _shots[slot].OfPress(skill, press, Time.unscaledTime, false, number), "did a plain dash");
            GoOut(slot, _things[slot].OfPress(skill, press, Time.unscaledTime, false, number), "did a plain dash");
            RefusedThings.TakeBack(slot, skill, press, false, number);
            RefusedAttacks.TakeBack(slot, skill, press, false, number);
            RefusedCasts.WasPlain(wizard, skill, press, number);
            StatusesBack.NeverWas(wizard, skill, press, false, number);
            RefusedSounds.TakeBack(slot, skill, press, false, number, wasPlain: true);
        }

        /// <summary>Host: the blow has just cut the present cast of this arcana short.</summary>
        internal static void Describe(WizardHit hit, Player wizard, int skill)
        {
            var cut = CutNow(wizard.playerID, skill);
            hit.Press = cut.Cast.Press;
            hit.Cast = cut.Cast.Number;
            hit.Made = cut.Made;
            hit.Held = cut.Held;
            hit.HeldX = cut.HeldX;
            hit.HeldY = cut.HeldY;
        }

        /// <summary>Host: this cast ends, and the game drops so many of its shots, which never left the hand (HeldShots).</summary>
        internal static void Dropped(Player.SkillState arcana, int shots)
        {
            var wizard = arcana.parent;
            int skill = wizard == null ? -1 : AttackDice.ButtonOf(arcana);
            if (shots > 0 && skill >= 0 && skill < InputState.Skills && wizard!.playerID >= 0 && wizard.playerID < _made.Length)
                _made[wizard.playerID].Drop(AttackDice.LastCast(wizard.playerID, skill), shots);
        }

        private static CutCast CutNow(int slot, int skill)
        {
            var cast = AttackDice.LastCast(slot, skill);
            // Ice begins after the blow has been told: until then the wizard is in its cast, and what it holds is dropped a moment later.
            var wizard = GameController.playerScripts[slot];
            var now = wizard != null && wizard.fsm != null ? wizard.fsm.currentState as Player.SkillState : null;
            int held = now != null && ReferenceEquals(now, AttackDice.CastBy(wizard!, skill, cast.Press)) ? HeldShots.Of(now, "").Count : 0;
            Vector2 ended = HandBursts.PlaceOf(slot, cast);
            return new CutCast
            {
                HeldX = ended.x, HeldY = ended.y,
                Cast = cast,
                Made = ShotTargetSync.HasCloud(slot, cast) ? WizardHit.GoesOn : WireFit.Byte("shots of a cut cast", _made[slot].LeftBy(cast, held), WizardHit.GoesOn - 1),
                Held = WireFit.Byte("shots a cut cast held", _made[slot].HeldBy(cast, held))
            };
        }

        private static void Falls(Player.PlayerFallState __instance) => Ends(__instance.parent);
        private static void Dies(Player.DeadState __instance) => Ends(__instance.parent);
        private static void IsPulled(Player.PlayerTeleToLocState __instance) => Ends(__instance.parent); // out of a pit: that cast was ended by the fall
        internal const string Pull = "pull";

        private static void Ends(Player wizard)
        {
            if (!NetManager.IsConnected || !NetManager.IsHost || wizard == null || wizard.playerID < 0 || wizard.playerID >= _byFall.Length) return;
            int slot = wizard.playerID;
            // One that dies over a pit falls first, and dies again at the end of that: the cast was ended by the first of them.
            if (wizard.fsm.previousState is Player.PlayerFallState || wizard.fsm.previousState is Player.DeadState) return;
            var before = wizard.fsm.previousState as Player.SkillState;
            int skill = before == null ? -1 : PlayerStateSync.SlotOf(wizard, before);
            _byFall[slot] = skill < 0 ? default(CutCast) : CutNow(slot, skill);
            _byFall[slot].Fired = skill >= 0 && SwingWays.HasWorked(before!);
            Vector2 at = skill < 0 ? (Vector2)wizard.transform.position : DashEndPlace.PlaceOf(wizard, skill);
            _byFall[slot].Met = PlayerStateSync.InputSeenBy(slot);
            _byFall[slot].Begun = NewestPress(slot, _byFall[slot].Met);
            _byFall[slot].X = at.x;
            _byFall[slot].Y = at.y;
        }

        /// <summary>Host: the newest press with which this wizard has begun a cast, see NeverCast.NeverBegan.</summary>
        internal static ushort NewestPress(int slot, ushort met) => NeverCast.NewestPress(LastCasts(slot), met);

        private static IEnumerable<CastId> LastCasts(int slot)
        {
            for (int skill = 0; skill < InputState.Skills; skill++) yield return AttackDice.LastCast(slot, skill);
        }

        /// <summary>Host: the cast that this wizard's fall, pull or death ended.</summary>
        internal static CutCast CutByFall(int slot) => _byFall[slot];

        /// <summary>
        /// Guest: the host's blow cut a cast short. Before the blow is shown. isNewest: no later blow stopped the wizard here already;
        /// after that one it can have cast again with the same press.
        /// </summary>
        internal static void EndCast(Player wizard, WizardHit hit, bool isNewest)
        {
            if (hit.Cut == 0) _named[hit.Slot] = new CastId { Skill = 0, Press = hit.Press, Number = hit.Cast }; // only a held basic arcana strikes on with one press
            if (hit.Cut != WizardHit.NoCast)
                EndCast(wizard, new CutCast { Cast = new CastId { Skill = hit.Cut, Press = hit.Press, Number = hit.Cast }, Made = hit.Made, Held = hit.Held, HeldX = hit.HeldX, HeldY = hit.HeldY, Fired = (hit.Flags & HitFlags.CastFired) != 0 },
                    "was hit", isNewest, (hit.Flags & HitFlags.Stunned) != 0 ? "Hurt" : "");
        }

        private static PaidCasts[] NewPaid() => Enumerable.Range(0, NetManager.MaxSlots).Select(_ => new PaidCasts()).ToArray();

        /// <summary>
        /// Guest: the host's wizard is falling. With every news of that and before the fall is shown: the own wizard can go on
        /// casting for a moment (OwnFall), and what it fires meanwhile goes out too. Or it has died, once before that is shown.
        /// </summary>
        /// <param name="died">The fall came after the death, see DiedFirst.</param>
        internal static void EndByFall(Player wizard, CutCast cut, string by, bool died = false)
        {
            int slot = wizard.playerID;
            _basics[slot].Lose();
            if (!cut.Cast.IsKnown) return;
            DashEndPlace.Cut(wizard, cut.Cast, cut.X, cut.Y, cut.Met);
            if (cut.Fired && !cut.Cast.Equals(_finished[slot]) && cut.Cast.Equals(AttackDice.LastCast(slot, cut.Cast.Skill)))
            {
                _finished[slot] = cut.Cast;
                WizardHitSync.FinishCast(wizard, cut.Cast, by);
            }
            // It fell or died in the frame of the cast, and this copy never cast: its arcana was ready while the others' rested
            // (moments-4 2026-12-28_13-43-03, shot.strike-1.death.guest, 0 against 4.1 s). As after a blow (WizardHitSync).
            if (slot != NetManager.OwnSlot && by != Pull && _paid[slot].Owes(cut.Cast, AttackDice.LastCast(slot, cut.Cast.Skill))) PlayerStateSync.PayForCast(wizard, cut.Cast.Skill);
            EndCast(wizard, cut, by == "fall" ? "had begun to fall" : by == Pull ? "was pulled away" : "had died",
                isNewest: by != Pull, next: !died && by == "fall" || by == Pull ? "" : "Dead"); // the own one flies as soon as it hears of it, and can cast anew while the host still tells of the pull
        }

        private static void EndCast(Player wizard, CutCast cut, string what, bool isNewest, string next)
        {
            var cast = cut.Cast;
            if (!cast.IsKnown || cut.Made == WizardHit.GoesOn) return;
            int slot = wizard.playerID;
            ShotTargetSync.EndCloud(slot, cast);
            bool andLater = isNewest && slot == NetManager.OwnSlot; // it goes on until the news is here
            var state = wizard.fsm.currentState as Player.SkillState;
            // The host's wizard never made these.
            var beyond = _shots[slot].BeyondTheCut(cast, cut.Made + cut.Held, Time.unscaledTime, andLater, cut.Fired);
            // The host's still held these, and they ended there in the hand. Here they have left it: a ball of water went out without its drops and its sound
            // (soak-versus-4p 2026-12-30_08-25-10, 1290.8 s).
            var inHand = _shots[slot].BeyondTheCut(cast, cut.Made, Time.unscaledTime);
            var held = beyond.Count + inHand.Count == 0 ? beyond : HeldShots.Of(state, next);
            // What this wizard still holds the game drops with the blow, as on the host. To end it here as well would end it twice.
            inHand.RemoveAll(held.Contains);
            // But not what the host's wizard never made: a hammer that ends in the hand bursts, and on a guest's screen it struck two wizards before the host's
            // had one (soak-versus-4p 2026-12-29_22-02-09, 1749.6 s). It goes here, and the state lets go of it.
            foreach (var shot in beyond.FindAll(held.Contains)) HeldShots.LetGo(state!, shot);
            HandBursts.Hear(wizard, cut, inHand, madeHere: _made[slot].MadeBy(cast) > 0);
            var arcana = AttackDice.CastBy(wizard, cast.Skill, cast.Press);
            bool brokeThere = HeldShots.BrokeThere(arcana, next, cut.Fired);
            GoOut(wizard, beyond, what + " before it", brokeThere);
#if DEBUG
            int puffs = _withAPuff;
#endif
            // The game lets a ball of fire fall from the hand without its blast.
            GoOut(wizard, inHand.FindAll(shot => shot is Fireball), what + " with it in the hand", hostHadIt: true);
            GoOut(wizard, inHand.FindAll(shot => !(shot is Fireball)), what + " with it in the hand", brokeThere: true, thrownHere: !brokeThere, hostHadIt: true); // arrows that hung in the air there had been made for everybody
#if DEBUG
            if (HeldShots.BreaksThem(arcana, next)) BrokenInFlight[slot] += _withAPuff - puffs;
#endif
            GoOut(slot, _things[slot].BeyondTheCut(cast, cut.Made, Time.unscaledTime, andLater)
                .FindAll(thing => !(thing.It is Projectile shot && held.Contains(shot)) && !UnthrownBalls.BackInHand(wizard, cast, thing.It)), what + " before it", swordsBreak: true);
            // While the dash runs here too, the game takes it as the blow or the death is shown.
            if (HeldShots.LeftAtTheEnd(arcana, next) is Type kind && !(ReferenceEquals(wizard.fsm.currentState, arcana) && AttackDice.LastCast(slot, cast.Skill).Equals(cast)))
                RefusedThings.TakeOfCast(slot, cast, kind, brokeThere);
            if (cut.MadeNothing) RefusedSounds.WorkNeverCame(slot, cast);
            if (HeldShots.NeverSetOff(arcana, cut.Fired) is Type inTheHand) RefusedThings.TakeOfCast(slot, cast, inTheHand, false, wasHeld: true);
            if (!cast.Equals(_cutBefore[slot]) && CutBefore.TakeBack(wizard, cut))
            {
                _cutBefore[slot] = cast;
                ThrottledLog.Info("cut-before", $"[Shots] P{slot}: the host's wizard {what} before {arcana?.skillID} did its work; what it made here goes out");
            }
            // A blow stopped this strike there before it struck. Its box is there for one frame more than the blow, invisible, and struck with it
            // (Explosive Charge, soak-versus-4p 2026-12-29_22-02-09, 1807.2 s). RefusedThings and RefusedAttacks know it by its number.
            else if (cut.StruckNothing && arcana is Player.MeleeAttackState && !cast.Equals(_cutBefore[slot]))
            {
                _cutBefore[slot] = cast;
                TakeStroke(slot, cast);
            }
            // Of a cast that works in steps, those that the host's had not come to.
            else if (cut.Made < WizardHit.GoesOn && StepShots.IsNumbered(arcana)) RefusedThings.TakeBeyond(slot, cast, cut.Made, andLater);
            if (cast.Equals(AttackDice.LastCast(slot, cast.Skill)) && VolleyShots.FireOwed(slot, cast.Skill, () => _made[slot].MadeBy(cast) < cut.Made))
                Plugin.Log.LogInfo($"[Shots] P{slot}: the host's volley had fired {cut.Made} shots when it {what}; the missing ones fired here");
            else if (cast.Equals(AttackDice.LastCast(slot, cast.Skill)) && StepShots.CatchUp(wizard, cast.Skill, () => arcana != null && SentBy(arcana) < cut.Made
                         || HeldShots.BreaksThem(arcana, next) && _made[slot].MadeBy(cast) < cut.Made + cut.Held))
                Plugin.Log.LogInfo($"[Shots] P{slot}: {arcana?.skillID} of the host's wizard had made {cut.Made} and held {cut.Held} when it {what}; the missing ones made here");
            // The darts leave the hand one after the other.
            for (int i = 0; i < 3 && cast.Equals(AttackDice.LastCast(slot, cast.Skill)) && wizard.fsm.currentState is Player.AirDartBasic darts
                            && !darts.attackExecuted && _made[slot].MadeBy(cast) < cut.Made; i++) SwingWays.StrikeNow(darts);
            // The strike at the end of a leap or a dash. After it, what the strike throws is counted.
            if (cast.Equals(AttackDice.LastCast(slot, cast.Skill)) && _made[slot].MadeBy(cast) < cut.Made) LateStrikes.StrikeOwed(wizard, cast.Skill, () => _made[slot].MadeBy(cast) < cut.Made);
            else if (_made[slot].MadeBy(cast) > cut.Made) LateStrikes.TakeAhead(wizard, cast);
            if (cast.Equals(AttackDice.LastCast(slot, cast.Skill))) HeldShots.HadShotOff(wizard, arcana, next, cut.Made);
            StatusesBack.NeverWorked(wizard, arcana, cut);
            WeaponsBack.Cut(wizard, cut, andLater);
            ArcanaMemory.CutThere(wizard, cut);
            if (andLater) RefusedCounts.NoneAfter(slot, cast);
        }

        /// <summary>Guest: this thing of a cast that goes on was made here only. It goes out.</summary>
        internal static void TakeBack(int slot, Component it, string name, string skill, float madeAt)
        {
            RefusedAttacks.TakeMadeBy(it);
            if (SyncRecorder.On) SyncRecorder.ThingTakenBack(slot, name, skill, Time.unscaledTime - madeAt, true);
            RefusedSounds.GoesOut(slot, it);
            CastThings.End(it);
        }

        /// <param name="swordsBreak">The host's wizard had begun that cast: an ice sword was in its hand from the first frame on, and broke there with its splinters and their sound, which
        /// the guests missed (cast-back-swords 2026-12-30_12-27-34, 12.5 s).</param>
        private static void GoOut(int slot, List<CastThings.Thing> things, string why, bool swordsBreak = false)
        {
            foreach (var thing in things)
            {
#if DEBUG
                ThingsTakenBack[slot]++;
#endif
                RefusedAttacks.TakeMadeBy(thing.It);
                bool there = thing.It != null;
                if (SyncRecorder.On) SyncRecorder.ThingTakenBack(slot, thing.Name, thing.Skill, Time.unscaledTime - thing.At, there);
                RefusedSounds.GoesOut(slot, thing.It);
                if (thing.It == null) continue; // it has ended by itself
                Plugin.Log.LogInfo($"[Shots] P{slot}: {thing.Name} goes out, the host's wizard {why}");
                if (swordsBreak && thing.It is IceChargeSword sword) sword.EndAttack(); // as UseIceChargeSwordBasic.OnExit does before the strike
                CastThings.End(thing.It);
            }
        }

        private static void GoOut(Player wizard, List<Projectile> shots, string why, bool brokeThere = false, bool thrownHere = false, bool hostHadIt = false)
        {
            int slot = wizard.playerID;
            foreach (var shot in shots)
            {
#if DEBUG
                TakenBack[slot]++;
#endif
                RefusedAttacks.TakeMadeBy(shot); // before it ends: its end can make something that is seen to there
                bool there = ShotTakeBack.IsStillThere(shot, wizard);
                // The game has dropped it from the hand and destroys it at the end of this frame. To end it here as well would play its
                // blast: a fire ball went off so on a friend's screen (stun-edge 2026-12-28_04-28-02, 33.0 s).
                bool dropped = !ReferenceEquals(shot, null) && _droppedInHand.ContainsKey(shot);
                if (!ReferenceEquals(shot, null) && SyncRecorder.On && _firedAt.TryGetValue(shot, out float at))
                {
                    if (dropped && _droppedInHand.TryGetValue(shot, out string name))
                    {
                        if (name.Length > 0) SyncRecorder.ProjectileTakenBack(name, wizard, Time.unscaledTime - at, true);
                    }
                    // "gone", which the comparison takes for one that both have if the host has it. But "back" for one that flew here only (tools/SyncCompare/DroppedShots.cs).
                    else if (shot != null && brokeThere && !thrownHere) SyncRecorder.ThingTakenBack(slot, shot.name.Replace("(Clone)", "").Replace(Globals.generatedPostfix, ""), "", Time.unscaledTime - at, there);
                    else if (shot != null) SyncRecorder.ProjectileTakenBack(shot, wizard, Time.unscaledTime - at, there);
                }
                if (dropped) _droppedInHand[shot!] = ""; // recorded once, and still not to be ended by RefusedAttacks, which comes next (IsDropped)
                if (there) RefusedSounds.GoesOut(slot, shot, hostHadIt, brokeThere);
                if (shot == null || !there || dropped) continue;
                Plugin.Log.LogInfo($"[Shots] P{slot}: {shot.name} goes out, the host's wizard {why}");
#if DEBUG
                if (shot is EarthShot) RocksTakenBack++;
#endif
                ShotTakeBack.NeverWas(shot, brokeThere);
#if DEBUG
                if (brokeThere) _withAPuff++;
                if (shot != null && shot.gameObject.activeSelf && !shot.destroyOnDisable) StillFlying++;
#endif
            }
        }
    }
}
