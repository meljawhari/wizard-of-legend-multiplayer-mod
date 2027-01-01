using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // While Chaos Weapons hang around a wizard, each of its casts lets one go as it does its work, and a signature all of them as it begins. A guest is ahead of the
    // host: a blow stops a cast there that has done its work here. The arrow of that cast went out with the news, and the weapon flew on: two of them struck on the
    // guest's own screen alone, and it had two fewer than the host's wizard for the next five seconds (soak-versus-4p 2026-12-29_22-02-09, 824.7 and 825.9 s).
    // A weapon draws back for half a second before it flies. If the news comes within that, it returns to its wizard and has the time left that it had.
    // One that flies already goes on.
    // It comes back in every way in which a cast is taken back (LateShots; coverage/taken-along.tsv). The first two ways were a refused press and a cut cast. An Earth Spike that the host's wizard never began,
    // for a blow met it first, went out without its weapon: that struck twice on its player's own screen alone, and since the row was one short, the next cast let the fire weapon go there and the first
    // one elsewhere (soak-versus-4p 2026-12-30_15-26-47, 1712.2 to 1722.5 s).
    [ModFeature]
    internal static class WeaponsBack
    {
        private sealed class LetGo
        {
            internal ChaosWeapon It = null!;
            internal Player.UseChaosWeapons Of = null!;
            internal int Place;
            internal float At, FlightLeft, LifeLeft, BuffLeft;
            internal bool LooksRight;
            internal Vector3 Turn, PictureTurn, Spin;
        }

        private static readonly AccessTools.FieldRef<Player.UseChaosWeapons, ChaosWeapon[]> Weapons =
            AccessTools.FieldRefAccess<Player.UseChaosWeapons, ChaosWeapon[]>("cwArray");
        private static readonly AccessTools.FieldRef<ChaosWeapon, bool> IsLetGo = AccessTools.FieldRefAccess<ChaosWeapon, bool>("releaseQueued"),
            Flies = AccessTools.FieldRefAccess<ChaosWeapon, bool>("relCompleted"), LooksRight = AccessTools.FieldRefAccess<ChaosWeapon, bool>("isBladeRight");
        private static readonly AccessTools.FieldRef<ChaosWeapon, int> DrawsBack = AccessTools.FieldRefAccess<ChaosWeapon, int>("relStopwatchID");
        private static readonly AccessTools.FieldRef<Projectile, int> FlightClock = AccessTools.FieldRefAccess<Projectile, int>("flyStopwatchID"),
            LifeClock = AccessTools.FieldRefAccess<Projectile, int>("lifeStopwatchID");
        private static readonly AccessTools.FieldRef<Projectile, Vector3> Spin = AccessTools.FieldRefAccess<Projectile, Vector3>("rotationVector");
        private static readonly AccessTools.FieldRef<Projectile, GameObject> Picture = AccessTools.FieldRefAccess<Projectile, GameObject>("projectileSprite");
        private static readonly AccessTools.FieldRef<Projectile, Animator> Moves = AccessTools.FieldRefAccess<Projectile, Animator>("anim");
        private static readonly System.Reflection.MethodInfo LookLeft = AccessTools.DeclaredMethod(typeof(ChaosWeapon), "SetDirection", new[] { typeof(bool) });


        private static UnfiredShots<LetGo>[] _gone = New();
        private static Player.UseChaosWeapons? _of; // guest: they are asked to let go right now, by _by
        private static Player.SkillState? _by;
        private static bool _begins;
        private static float _buffLeft;

        private static UnfiredShots<LetGo>[] New()
        {
            var all = new UnfiredShots<LetGo>[NetManager.MaxSlots];
            for (int i = 0; i < all.Length; i++) all[i] = new UnfiredShots<LetGo>();
            return all;
        }

        private static void Patch(Harmony h)
        {
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(WeaponsBack), name);
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.UseChaosWeapons), "OnSkillEnter"), prefix: Own(nameof(CastBegins)), finalizer: Own(nameof(Asked)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.UseChaosWeapons), "OnSkillExec"), prefix: Own(nameof(CastWorks)), finalizer: Own(nameof(Asked)));
            h.Patch(AccessTools.DeclaredMethod(typeof(ChaosWeapon), "FireWeapon"), prefix: Own(nameof(Goes)));
        }

        private static void ForgetGone()
        {
            foreach (var gone in _gone) gone.Forget(one => one.It == null);
        }

        private static void OnSessionEnd()
        {
            _gone = New();
            _begins = false;
            _buffLeft = 0f;
            Asked();
        }

        private static void CastBegins(Player.UseChaosWeapons __instance, Player.SkillState __0) => Ask(__instance, __0, true);
        private static void CastWorks(Player.UseChaosWeapons __instance, Player.SkillState __0) => Ask(__instance, __0, false);

        private static void Ask(Player.UseChaosWeapons weapons, Player.SkillState by, bool begins)
        {
            if (!NetManager.IsConnected || NetManager.IsHost) return;
            _of = weapons;
            _by = by;
            _begins = begins;
            _buffLeft = RefusedCasts.BuffLeft(weapons);
        }

        private static void Asked()
        {
            _of = null;
            _by = null;
        }

        // Before the game sets its clocks anew.
        private static void Goes(ChaosWeapon __instance)
        {
            if (_of == null || _by == null) return;
            var cast = LateShots.CastOf(_by);
            if (!cast.IsKnown) return;
            int slot = _by.parent.playerID;
            var one = new LetGo
            {
                It = __instance, Of = _of, Place = Array.IndexOf(Weapons(_of), __instance), At = Time.time, BuffLeft = _buffLeft,
                FlightLeft = ChaosStopwatch.GetRemainingTime(FlightClock(__instance)), LifeLeft = ChaosStopwatch.GetRemainingTime(LifeClock(__instance)),
                LooksRight = LooksRight(__instance), Turn = __instance.transform.localEulerAngles, Spin = Spin(__instance),
                PictureTurn = Picture(__instance) != null ? Picture(__instance).transform.localEulerAngles : Vector3.zero,
            };
            _gone[slot].Fired(one, cast.Skill, -1, slot == NetManager.OwnSlot ? NetManager.LastInputSeq : NetManager.MetInput(slot), cast.Press, Time.unscaledTime, cast,
                _begins ? UnfiredShots<LetGo>.AsItBegan : UnfiredShots<LetGo>.OfARelic);
#if DEBUG
            LetGoHere++;
#endif
        }

        /// <summary>Guest: something cut this cast short on the host.</summary>
        internal static void Cut(Player wizard, CutCast cut, bool andLater)
        {
            var arcana = AttackDice.CastBy(wizard, cut.Cast.Skill, cut.Cast.Press);
            bool saysSoFirst = arcana is Player.MeleeAttackState || arcana is Player.ProjectileChainAttackState || arcana is Player.UseFireBombard;
            Return(wizard, _gone[wizard.playerID].BeyondTheCut(cut.Cast, WizardHit.GoesOn, Time.unscaledTime, andLater, WeaponsLetGo.HadLetGo(cut.Fired, cut.Made, saysSoFirst)));
        }

        /// <summary>Guest: the host's wizard never cast with this press, or not this cast of it.</summary>
        internal static void Refused(Player wizard, int skill, ushort press, bool later, int number = 1) =>
            Return(wizard, _gone[wizard.playerID].OfPress(skill, press, Time.unscaledTime, later, number));

        /// <summary>Guest: the host's wizard has died, and met no input after this one. The weapons stay around it, and go off when their time is up.</summary>
        internal static void Died(Player wizard, ushort met, bool own) =>
            Return(wizard, _gone[wizard.playerID].NotOnTheHost(met, own, skill => 0, Time.unscaledTime));

        /// <summary>A cast begins under the name of one that never was, whose weapons have come back.</summary>
        internal static void NamedAgain(int slot, CastId cast) => _gone[slot].OfPress(cast.Skill, cast.Press, Time.unscaledTime, false, cast.Number);

        private static void Return(Player wizard, List<LetGo> gone)
        {
            foreach (var one in gone) Return(wizard, one);
        }

        private static void Return(Player wizard, LetGo one)
        {
            var it = one.It;
            if (it == null || !it.gameObject.activeSelf || !IsLetGo(it) || one.Place < 0) return;
            var all = Weapons(one.Of);
            if (all[one.Place] != null) return; // there are new ones already
            if (Flies(it))
            {
                ThrottledLog.Info("weapon-gone", $"[Weapons] P{wizard.playerID}: one flies already that the host's cast never let go", burst: 5);
                return;
            }
            float ago = Time.time - one.At;
            IsLetGo(it) = false;
            ChaosStopwatch.Stop(DrawsBack(it));
            AttackDice.Again(it, "FireWeapon"); // the host's rolls for the first time when it goes
            ChaosStopwatch.Refresh(FlightClock(it), WeaponsLetGo.StillLeft(one.FlightLeft, ago));
            if (one.LifeLeft > 0f) ChaosStopwatch.Refresh(LifeClock(it), WeaponsLetGo.StillLeft(one.LifeLeft, ago));
            it.transform.localEulerAngles = one.Turn;
            Spin(it) = one.Spin;
            if (Picture(it) != null) Picture(it).transform.localEulerAngles = one.PictureTurn;
            LookLeft.Invoke(it, new object[] { !one.LooksRight });
            if (Moves(it) != null) Moves(it).Play("Idle", -1, 0f);
            all[one.Place] = it;
            HangOn(wizard, one.Of, WeaponsLetGo.StillLeft(one.BuffLeft, ago));
#if DEBUG
            CameBack++;
#endif
            ThrottledLog.Info("weapon-back", $"[Weapons] P{wizard.playerID}: one comes back, the host's cast never let it go", burst: 5);
        }

        // With the last weapon the game ends the whole arcana, and later casts would let none go.
        private static void HangOn(Player wizard, Player.UseChaosWeapons weapons, float sec)
        {
            if (RefusedCasts.BuffLeft(weapons) > 0f) return;
            if (!weapons.buffIsActive)
            {
                RefusedCasts.GoOn(wizard, weapons, sec);
                return;
            }
            weapons.durationStopwatch.IsRunning = true; // its end has not been looked at yet
            ChaosStopwatch.Refresh(weapons.durationStopwatch.ID, sec);
        }

#if DEBUG
        internal static int LetGoHere, CameBack; // for weapons-back

        /// <summary>The weapons that hang around this wizard, and the longest time that one of them has left (s).</summary>
        internal static int Hanging(Player wizard, out float left)
        {
            left = 0f;
            int count = 0;
            if (!wizard.skillsDict.TryGetValue(Arcana, out var arcana) || !(arcana is Player.UseChaosWeapons weapons)) return 0;
            foreach (var one in Weapons(weapons))
            {
                if (one == null || IsLetGo(one)) continue;
                count++;
                left = Mathf.Max(left, ChaosStopwatch.GetRemainingTime(FlightClock(one)));
            }
            return count;
        }

        /// <summary>For the test: all but the first so many go, on this screen, without a sound.</summary>
        internal static void Leave(Player wizard, int count)
        {
            var all = Weapons((Player.UseChaosWeapons)wizard.skillsDict[Arcana]);
            for (int i = count; i < all.Length; i++)
            {
                if (all[i] != null) CastThings.End(all[i]);
                all[i] = null!;
            }
        }

        internal const string Arcana = "UseChaosWeapons";
#endif
    }
}
