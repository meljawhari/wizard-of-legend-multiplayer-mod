using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // An archer draws with the arrow on its bow and then lets it fly; the frost archer makes five and lets them fly one after the
    // other. Counted like the volley of a mage (MageVolley): each arrow that appears and each that flies is a step, the next state and a
    // death say how many there were on the host, and the copy goes on to that step and no further.
    // An archer can also change its mind as it draws and use another skill. If the host's had no arrow by then, the copy makes none.
    [ModFeature]
    internal static class ArcherVolley
    {
        private static readonly AccessTools.FieldRef<FrostArcher.FrostArcherAttackState, List<IceShard>> Shards =
            AccessTools.FieldRefAccess<FrostArcher.FrostArcherAttackState, List<IceShard>>("projectileList");
        private static readonly AccessTools.FieldRef<FrostArcher.FrostArcherAttackState, int> Made =
            AccessTools.FieldRefAccess<FrostArcher.FrostArcherAttackState, int>("projectileCounter");
        private static readonly AccessTools.FieldRef<FlameArcher.FlameArcherFireArrowState, FireArrow[]> FireArrows =
            AccessTools.FieldRefAccess<FlameArcher.FlameArcherFireArrowState, FireArrow[]>("fireArrowArray");

        private static void Patch(Harmony h)
        {
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(ArcherVolley), name);
            foreach (var attack in new[] { typeof(Archer.ArcherAttackSkillState), typeof(SuperArcher.SuperArcherAttackState) })
                h.Patch(AccessTools.DeclaredMethod(attack, "OnEnter"), postfix: Own(nameof(Begins)));
            foreach (var attack in new[] { typeof(Archer.ArcherAttackSkillState), typeof(FrostArcher.FrostArcherAttackState), typeof(SuperArcher.SuperArcherAttackState) })
                h.Patch(AccessTools.DeclaredMethod(attack, "Update"), prefix: Own(nameof(Before)), postfix: Own(nameof(After)));
            foreach (var attack in new[] { typeof(Archer.ArcherAttackSkillState), typeof(FlameArcher.FlameArcherFireArrowState),
                         typeof(FrostArcher.FrostArcherAttackState), typeof(SuperArcher.SuperArcherAttackState), typeof(WindArcher.WindArcherChargedArrowState) })
                h.Patch(AccessTools.DeclaredMethod(attack, "ReleaseProjectile"), prefix: Own(nameof(LetsGo)));
        }

        internal static bool Counts(IState? attack) => attack is Archer.ArcherAttackSkillState || attack is SuperArcher.SuperArcherAttackState;

        /// <summary>How far this attack is, 0 = nothing is there yet or it is none of an archer's.</summary>
        internal static int StepsOf(IState? attack)
        {
            switch (attack)
            {
                case FrostArcher.FrostArcherAttackState frost: return 2 * Made(frost) - Shards(frost).Count;
                case Archer.ArcherAttackSkillState shot: return Steps(shot.projectileCreated, shot.projectileReleased);
                case SuperArcher.SuperArcherAttackState shot: return Steps(shot.projectileCreated, shot.projectileReleased);
                default: return 0;
            }
        }

        /// <summary>The sound of the bow being drawn, a quarter into the draw. It comes between two steps, so a blow and a death say it by themselves: hit 16 ms after it,
        /// an archer had made it on no guest's screen (playthrough-earth 2026-12-28_11-06-13, 875.4 s, and -loop 10-42-21, 1926.0 s).</summary>
        internal static bool Sounded(IState? attack) =>
            attack is Archer.ArcherAttackSkillState bow ? BowSounded(bow) : attack is SuperArcher.SuperArcherAttackState large && LargeBowSounded(large);

        private static readonly AccessTools.FieldRef<Archer.ArcherAttackSkillState, bool> BowSounded =
            AccessTools.FieldRefAccess<Archer.ArcherAttackSkillState, bool>("drawSoundPlayed");
        private static readonly AccessTools.FieldRef<SuperArcher.SuperArcherAttackState, bool> LargeBowSounded =
            AccessTools.FieldRefAccess<SuperArcher.SuperArcherAttackState, bool>("drawSoundPlayed");

        private static readonly AccessTools.FieldRef<Archer.ArcherAttackSkillState, float> Charge = AccessTools.FieldRefAccess<Archer.ArcherAttackSkillState, float>("chargeTime");
        private static readonly AccessTools.FieldRef<SuperArcher.SuperArcherAttackState, float> LargeCharge = AccessTools.FieldRefAccess<SuperArcher.SuperArcherAttackState, float>("chargeTime");
        private const float SoundsAt = 0.25f; // of the draw (Update)

        /// <summary>Guest: the host's bow was heard in the attack that the copy leaves now, and lasted so long. If the copy's was not, it is now.</summary>
        internal static void SoundOfTheBow(Entity archer, float ranOnHost)
        {
            var attack = archer.fsm!.currentState;
            if (Sounded(attack)) return;
            float heardFor = float.PositiveInfinity; // a frost archer's rings on after its attack
            if (attack is Archer.ArcherAttackSkillState bow)
            {
                BowSounded(bow) = true;
                if (!(bow is FrostArcher.FrostArcherAttackState)) heardFor = ranOnHost - SoundsAt * Charge(bow);
            }
            else if (attack is SuperArcher.SuperArcherAttackState large)
            {
                LargeBowSounded(large) = true;
                heardFor = ranOnHost - SoundsAt * LargeCharge(large);
            }
            else return;
            DrawFor(archer, heardFor);
        }

        /// <summary>The sound of a bow being drawn, for as long as the host's was heard. The attack stops its own as it ends, and that is in this frame.</summary>
        internal static void DrawFor(Entity archer, float sec)
        {
            var sound = SoundManager.PlayAudioWithDistance("ArcherAttackWindup", (Vector2)archer.transform.position, null, 24f, -1f, 1f, false);
            if (sound != null && sound.clip != null && sec < sound.clip.length) archer.StartCoroutine(StopAfter(sound, sound.clip, Mathf.Max(sec, 0f)));
            ThrottledLog.Info("bow-made-up", $"[EnemySync] The bow of {archer.name}, whose attack ended before its copy had come to that sound, is heard with the end");
        }

        private static IEnumerator StopAfter(AudioSource sound, AudioClip clip, float sec)
        {
            yield return new WaitForSeconds(sec);
            if (sound != null && sound.clip == clip) sound.Stop(); // else the game has given it to another sound
        }

        private static int Steps(bool created, bool released) => released ? 2 : created ? 1 : 0;

        // The arrows that can fly next, noted before an update. One list for all: an update does not run inside another, and
        // a guest asks every frame.
        private static readonly List<Projectile> _ready = new List<Projectile>(), _onBow = new List<Projectile>();

        private static void NoteReady(IState attack, List<Projectile>? into = null)
        {
            into = into ?? _ready;
            into.Clear();
            switch (attack)
            {
                case FrostArcher.FrostArcherAttackState frost:
                    foreach (var shard in Shards(frost)) into.Add(shard);
                    break;
                case FlameArcher.FlameArcherFireArrowState flames: into.AddRange(FireArrows(flames)); break;
                case Archer.ArcherAttackSkillState shot: into.Add(shot.currentProjectile); break;
                default: into.Add(((SuperArcher.SuperArcherAttackState)attack).currentProjectile); break;
            }
        }

        /// <summary>
        /// Host: this attack ends before an arrow was there for a frame. The game draws it, and in the same call it lets the archer
        /// change its mind, which takes it away again.
        /// </summary>
        internal static bool CameToNothing(IState? attack, EnemyNetId archer) =>
            attack is Archer.ArcherAttackSkillState && archer.VolleySteps == 0;

        private static readonly AccessTools.FieldRef<FrostArcher.FrostArcherAttackState, int> ShardClock =
            AccessTools.FieldRefAccess<FrostArcher.FrostArcherAttackState, int>("projectileSpawnStopwatchID");
        private static readonly AccessTools.FieldRef<FrostArcher.FrostArcherAttackState, int> FlyClock =
            AccessTools.FieldRefAccess<FrostArcher.FrostArcherAttackState, int>("projectileReleaseStopwatchID");

        /// <summary>Guest: the clock that the next arrow waits for has run out (MageVolley.MakeDue). The first is there with the first update, and not due to fly in it.</summary>
        internal static void MakeDue(IState attack)
        {
            if (attack is FrostArcher.FrostArcherAttackState frost)
            {
                if (frost.projectileCreated) ChaosStopwatch.Stop(frost.chargeDelayStopwatchID);
                MageVolley.RunsOut(frost.projectileCreated ? FlyClock(frost) : ShardClock(frost));
            }
            else if (attack is Archer.ArcherAttackSkillState bow && bow.projectileCreated)
            {
                ChaosStopwatch.Stop(bow.chargeStopwatchID);
                ChaosStopwatch.Stop(bow.chargeDelayStopwatchID);
            }
            else if (attack is SuperArcher.SuperArcherAttackState large && large.projectileCreated)
            {
                ChaosStopwatch.Stop(large.chargeStopwatchID);
                ChaosStopwatch.Stop(large.chargeDelayStopwatchID);
            }
        }

        /// <summary>Drawn by this attack and not let fly.</summary>
        internal static bool StillOnTheBow(IState attack, Projectile shot)
        {
            if (!(attack is Archer.ArcherAttackSkillState bow) || bow.projectileReleased) return false;
            NoteReady(attack, _onBow); // may be asked in the middle of an update
            bool on = _onBow.Contains(shot);
            _onBow.Clear();
            return on;
        }

        private static void Begins(Enemy.SkillState __instance)
        {
            if (EnemyStateSync.IdOf(__instance.fsm) is EnemyNetId archer)
            {
                archer.VolleySteps = 0;
                archer.DrawHeard = false;
                archer.Flown = null;
            }
        }

        private static bool Before(Enemy.SkillState __instance, out bool __state)
        {
            __state = NetManager.IsConnected && !NetManager.IsHost;
            if (__state) NoteReady(__instance);
            if (!NetManager.IsConnected || !(__instance is Archer.ArcherAttackSkillState bow) || StepsOf(bow) > 0 || !EnemyStateSync.CameToNothing(bow.fsm)) return true;
            if (EnemyStateSync.ChangedItsMind(bow.fsm)) SoundOfTheDraw(bow);
            return false;
        }

        /// <summary>Guest: the copy leaves its attack now. If it was in it for one frame only, it never had an update that could ask for that sound
        /// (last-shots 2026-12-28_23-41-39, *-turns-inside: heard in two of six tries). Not after an attack that the host's left in the moment in which it began: it drew nothing.</summary>
        internal static void SoundAsItLeaves(IState? attack, EnemyStateEntry end)
        {
            if (attack is Archer.ArcherAttackSkillState bow && StepsOf(bow) == 0 && !end.Choice && end.LastedMs > 0 && !EnemyTrack.Interrupts(end.State)) SoundOfTheDraw(bow);
        }

        /// <summary>Guest: the host's had an arrow on its bow in the attack that the copy leaves now, and the copy left before it had one.</summary>
        internal static void SoundOfTheArrow(IState? attack)
        {
            if (attack is Archer.ArcherAttackSkillState bow && StepsOf(bow) == 0) SoundOfTheDraw(bow);
        }

        // The host's drew its arrow and took it away again in one call. Nobody sees that arrow, but those of flame and wind archers sound as they are made
        // (CreateProjectile). Heard on the host only (playthrough-loop 2026-12-28 on 588, 1266.3 s).
        private static void SoundOfTheDraw(Archer.ArcherAttackSkillState bow)
        {
            if (!(EnemyStateSync.IdOf(bow.fsm) is EnemyNetId archer) || archer.DrawHeard) return;
            archer.DrawHeard = true;
            if (bow is FlameArcher.FlameArcherFireArrowState)
                SoundManager.PlayAudioWithDistance("FireArrowStart", (Vector2)Bow(bow.parent).position, null, 24f, -1f, SoundManager.StandardPitchRange, false);
            else if (bow is WindArcher.WindArcherChargedArrowState)
                SoundManager.PlayAudioWithDistance("WindBuildup", (Vector2)bow.parent.transform.position, null, 24f, 0.1f, 1f, false);
        }

        private static readonly AccessTools.FieldRef<Archer, Transform> Bow = AccessTools.FieldRefAccess<Archer, Transform>("arrowSpawn");

        // Guest: the host's archer went on to something else after so many steps. The copy, a little behind, lets no more fly.
        private static bool LetsGo(Enemy.SkillState __instance) =>
            !NetManager.IsConnected || NetManager.IsHost || VolleyLimit.MayLetGo(StepsOf(__instance), EnemyStateSync.HostsSteps(__instance.fsm));

        // Not for an arrow that appears in the very call that also ends the attack: nobody sees that one.
        private static void After(Enemy.SkillState __instance, bool __state)
        {
            Count(__instance, __state);
            _ready.Clear(); // or the last archer's arrows, and whom they were for, would stay in memory after their floor
        }

        private static void Count(Enemy.SkillState __instance, bool __state)
        {
            if (!ReferenceEquals(__instance.fsm.currentState, __instance) || !(EnemyStateSync.IdOf(__instance.fsm) is EnemyNetId archer)) return;
            int steps = StepsOf(__instance);
            if (steps == archer.VolleySteps) return;
            archer.VolleySteps = (byte)steps;
            archer.VolleySteppedAt = Time.time;
            archer.Flown = __state ? FlownOf(__instance) : null;
        }

        private static Projectile[]? FlownOf(Enemy.SkillState attack)
        {
            if (attack is FrostArcher.FrostArcherAttackState frost)
                return _ready.FindAll(shard => !Shards(frost).Contains((IceShard)shard)).ToArray();
            return StepsOf(attack) == 2 ? _ready.ToArray() : null;
        }
    }
}
