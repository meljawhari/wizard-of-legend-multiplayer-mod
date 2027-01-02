using System;
using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Diagnostics;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Guest: what a refused cast has made that strikes. Whatever a wizard's arcana makes, and whatever that makes in turn, the game
    // gives the wizard's name and the arcana's (Attack.SetAttackInfo): shots, waves, traps, auras, sentries, minions. Each is noted
    // with the press that had cast that arcana then, and all of them go when the host refuses that press. RefusedThings has rows for
    // what strikes nothing itself.
    // A thing that the host's cast made must never go. So nothing is taken of a press while another cast of the same arcana by the
    // same wizard has something here or had within some seconds, nor an object that had been used by an earlier press. What the
    // wizard's own code makes (its Update and FixedUpdate, which run its states) is of the present cast, however close the last one
    // was: a signature right after the plain cast was left standing on guests (refused-sweep on combined-444).
    [ModFeature]
    internal static class RefusedAttacks
    {
        private static readonly CastLedger<Attack> _made = new CastLedger<Attack>(
            attack => attack == null, attack => attack.gameObject.activeInHierarchy, attack => IsPooled(attack.gameObject),
            maker => maker is UnityEngine.Object thing && thing == null);
        private static readonly List<Attack> _late = new List<Attack>(); // made after their press was refused
        private static readonly Dictionary<Type, System.Reflection.FieldInfo?> _items = new Dictionary<Type, System.Reflection.FieldInfo?>();

        private static int _own = -1; // the wizard whose own code runs now

        private static void Init(BepInEx.Configuration.ConfigFile cfg) => Pump.Add(99, "late things of refused casts", EndLate);

        private static void Patch(Harmony h)
        {
            GoneThings.Sweep(_late, attack => attack == null);
#if DEBUG
            GoneThings.Sweep(Gone, attack => attack == null);
#endif
            var noted = new HarmonyMethod(typeof(RefusedAttacks), nameof(Note));
            h.Patch(AccessTools.Method(typeof(Attack), nameof(Attack.SetAttackInfo), new[] { typeof(string), typeof(string), typeof(int), typeof(bool) }), postfix: noted);
            h.Patch(AccessTools.Method(typeof(Attack), nameof(Attack.SetAttackInfo), new[] { typeof(AttackInfo), typeof(int) }), postfix: noted);
            foreach (string part in new[] { nameof(Player.Update), nameof(Player.FixedUpdate) })
                h.Patch(AccessTools.DeclaredMethod(typeof(Player), part), prefix: new HarmonyMethod(typeof(RefusedAttacks), nameof(OwnBegins)),
                    finalizer: new HarmonyMethod(typeof(RefusedAttacks), nameof(OwnEnds)));
        }

        private static void OwnBegins(Player __instance) => _own = __instance.playerID;

        private static void OwnEnds() => _own = -1;

        /// <summary>The wizard whose own code runs now, or -1.</summary>
        internal static int Own => _own;

        // A match in versus makes its wizards anew for each round and loads no scene (GoneThings).
        private static void ForgetGone()
        {
            float now = Time.unscaledTime;
            _made.ForgetGone(now);
        }

        private static void OnSessionEnd() => Forget();

        private static void OnSceneLoaded(string scene) => Forget();

        private static void Forget()
        {
            _made.Clear();
            _late.Clear();
            _poolItems = null;
#if DEBUG
            Gone.Clear(); // or it names the wizards of earlier floors (playthrough-earth 2026-12-29_20-50-34)
#endif
        }

        private static void Note(Attack __instance)
        {
            if (!NetManager.IsConnected || NetManager.IsHost) return;
#if DEBUG
            using var timed = Diagnostics.PatchCost.Measure();
#endif
            // Of a helper that is made here by the host's word: it is real there, and stays (REVIEW-466, L2).
            if (WizardHelpers.Creating)
            {
                _made.Forget(__instance);
                return;
            }
            WallReach.Made(__instance);
            var info = __instance.atkInfo;
            // Two relics and Dragon Grade make shots under the name of another arcana, which the wizard can have too. Its press 3523 of Fire Arc was refused, and about 2 s later the two arcs that
            // a relic added to its next strike went out with that on its own screen alone (fault-dropout-on-purchase 2027-01-02_12-12-21, 83.7 s). Who takes these back with their own cast: LateShots
            // and RefusedThings.
            if (info != null && LateShots.LendsAName(info.skillID))
            {
                _made.NoteLent(__instance, WizardCategory.SlotOf(info.skillCategory ?? "", NetManager.MaxSlots), Time.unscaledTime);
                return;
            }
            var maker = CastMakers.Running;
            // What a late one only sets off (a relic's burst as it hits) is not its own.
            if (maker != null && CastMakers.RunningLate && !IsOf(maker, info)) maker = null;
            if (maker != null)
            {
                Know(maker);
                if (_made.NoteBy(__instance, maker, Time.unscaledTime)) TooLate(__instance);
                return;
            }
            if (string.IsNullOrEmpty(info?.skillCategory))
            {
                NoteOwnNameless(__instance);
                return;
            }
            var wizards = GameController.playerScripts;
            int slot = WizardCategory.SlotOf(info!.skillCategory, NetManager.MaxSlots);
            if (slot < 0 || wizards == null || slot >= wizards.Length || wizards[slot] == null)
            {
                _made.Forget(__instance); // one of a pool that was a wizard's before
                return;
            }
            var arcana = wizards[slot].assignedSkills;
            int skill = 1; // the basic arcana is never taken back
            while (skill < arcana.Length && skill < InputState.Skills && (arcana[skill] == null || arcana[skill].skillID != info.skillID)) skill++;
            var cast = skill < arcana.Length && skill < InputState.Skills ? AttackDice.LastCast(slot, skill) : default(CastId);
            if (!cast.IsKnown)
            {
                _made.Forget(__instance);
                return;
            }
            if (_made.Note(__instance, slot, Arcana(skill, info.skillID), cast.Press, cast.Number, Time.unscaledTime, _own == slot)) TooLate(__instance);
        }

        private static void TooLate(Attack attack)
        {
            _late.Add(attack);
#if DEBUG
            if (_made.TryCast(attack, out int slot, out string arcana, out ushort press, out int number))
                RefusedThings.NoteAfterTheWord(slot, new CastId { Skill = int.Parse(arcana.Substring(0, arcana.IndexOf('/')), System.Globalization.CultureInfo.InvariantCulture),
                    Press = press, Number = (byte)(number == 0 ? Stays : number) }, attack.transform.root == attack.transform ? attack.name : attack.transform.parent.name);
#endif
        }

        // A blow without a name that the own code of a wizard makes in an arcana is of that cast: the bursts of a signature or a
        // rising dragon (refused-sweep on combined-449).
        private static void NoteOwnNameless(Attack attack)
        {
            var wizards = GameController.playerScripts;
            var wizard = _own >= 0 && wizards != null && _own < wizards.Length ? wizards[_own] : null;
            if (wizard != null && wizard.fsm.currentState is Player.SkillState state)
            {
                int skill = Array.IndexOf(wizard.assignedSkills, state);
                var cast = skill >= 1 && skill < InputState.Skills ? AttackDice.LastCast(_own, skill) : default(CastId);
                if (cast.IsKnown)
                {
                    if (_made.Note(attack, _own, Arcana(skill, state.skillID), cast.Press, cast.Number, Time.unscaledTime, true)) TooLate(attack);
                    return;
                }
            }
            _made.Forget(attack);
        }

        private static bool IsOf(object maker, AttackInfo? info)
        {
            if (string.IsNullOrEmpty(info?.skillCategory)) return true;
            return _made.TryMaker(maker, out int slot, out string arcana, out _, out _)
                && WizardCategory.SlotOf(info!.skillCategory, NetManager.MaxSlots) == slot && arcana.EndsWith("/" + info.skillID, StringComparison.Ordinal);
        }

        /// <summary>The cast that this maker is of is known.</summary>
        internal static bool Knows(object maker)
        {
            Know(maker);
            return _made.TryMaker(maker, out _, out _, out _, out _);
        }

        // A maker that was not noted as it was made is known by its own attack, if that was. One of a pool is handed out again
        // for a later cast, and is read anew.
        private static void Know(object maker)
        {
            if (!(maker is Component thing) || thing == null) return;
            bool pooled = IsPooled(thing.gameObject);
            if (!pooled && _made.TryMaker(maker, out _, out _, out _, out _)) return;
            var own = thing.GetComponentInChildren<Attack>(true);
            if (own != null && _made.TryCast(own, out _, out _, out _, out _)) _made.MakerRead(maker, own, Time.unscaledTime);
            else if (pooled) _made.ForgetRead(maker);
        }

        /// <summary>Guest: maker was made by this arcana of that wizard. made: by which cast, unknown: the last one.</summary>
        internal static void Makes(object maker, int slot, string arcanaID, CastId made = default(CastId))
        {
            var wizards = GameController.playerScripts;
            var wizard = wizards != null && slot >= 0 && slot < wizards.Length ? wizards[slot] : null;
            if (wizard == null) return;
            for (int skill = 1; skill < wizard.assignedSkills.Length && skill < InputState.Skills; skill++)
                if (wizard.assignedSkills[skill] != null && wizard.assignedSkills[skill].skillID == arcanaID)
                {
                    var cast = made.IsKnown ? made : AttackDice.LastCast(slot, skill);
                    if (cast.IsKnown) _made.Maker(maker, slot, Arcana(skill, arcanaID), cast.Press, cast.Number, Time.unscaledTime, CastMakers.Running);
                    return;
                }
        }

        internal static void Finished(object coroutine) => _made.ForgetMaker(coroutine);

        private const int Stays = 128; // the number of a cast whose things stay: later than any that a button held down gets to, and named by nobody

        /// <summary>The wizard's arcana that this maker is of.</summary>
        internal static bool TryMaker(object maker, out Player? wizard, out int skill, out CastId cast)
        {
            wizard = null;
            skill = -1;
            cast = default(CastId);
            Know(maker);
            if (!_made.TryMaker(maker, out int slot, out string arcana, out ushort press, out int number)) return false;
            var wizards = GameController.playerScripts;
            wizard = wizards != null && slot < wizards.Length ? wizards[slot] : null;
            skill = int.Parse(arcana.Substring(0, arcana.IndexOf('/')), System.Globalization.CultureInfo.InvariantCulture);
            cast = new CastId { Skill = skill, Press = press, Number = (byte)(number == 0 ? Stays : number) };
            return wizard != null;
        }

        /// <summary>The cast that this attack is of.</summary>
        internal static bool TryCast(Attack attack, out int slot, out CastId cast)
        {
            cast = default(CastId);
            if (!_made.TryCast(attack, out slot, out string arcana, out ushort press, out int number)) return false;
            cast = new CastId { Skill = int.Parse(arcana.Substring(0, arcana.IndexOf('/')), System.Globalization.CultureInfo.InvariantCulture), Press = press, Number = (byte)(number == 0 ? Stays : number) };
            return true;
        }

        // The place among the arcana and which one is in it: another arcana that was there before has nothing to do with this cast.
        /// <summary>See CastLedger.NamedAgain.</summary>
        internal static void NamedAgain(int slot, CastId cast, string id) => _made.NamedAgain(slot, Arcana(cast.Skill, id), cast.Press, cast.Number);

        private static string Arcana(int skill, string id) => skill + "/" + id;

        /// <summary>Guest: the host's cast has this one too, though the rest of what the cast made here goes.</summary>
        internal static void Keep(Component it)
        {
            foreach (var attack in it.GetComponentsInChildren<Attack>(true)) _made.Keep(attack);
        }

        /// <summary>Guest: the host's wizard met this press in a stun.</summary>
        internal static void TakeBack(int slot, int skill, ushort press, bool later = false, int number = 1)
        {
            var wizards = GameController.playerScripts;
            var wizard = wizards != null && slot < wizards.Length ? wizards[slot] : null;
            var arcana = wizard != null && skill < wizard.assignedSkills.Length ? AttackDice.CastBy(wizard, skill, press) : null;
            if (arcana == null) return;
#if DEBUG
            Plugin.Log.LogInfo($"[Shots] P{slot}: press {press} of {arcana.skillID} refused; noted of it: {_made.Describe(slot, Arcana(skill, arcana.skillID))}");
#endif
            CastLedger<Attack>.EndAll(_made.Refuse(slot, Arcana(skill, arcana.skillID), press, Time.unscaledTime, later, number), _end, _failed);
        }

        /// <summary>
        /// Guest: the host's wizard was stopped before it made this shot or thing, or never cast it. What it had made here goes with it, also if it is gone itself
        /// by now: the shot of a Flak Field was taken back, and the field that it had opened 14 ms after it left the hand stood there and struck on both guests'
        /// screens alone (moments-random 2026-12-28_22-25-18, 132.2 s).
        /// </summary>
        internal static void TakeMadeBy(Component? made)
        {
            if (ReferenceEquals(made, null)) return;
            float since = float.MinValue;
            // One of a pool that has flown before. One that is destroyed was of none.
            if (made != null && IsPooled(made.gameObject))
            {
                var own = made.GetComponentInChildren<Attack>(true);
                if (own == null || !_made.TryGet(own, out _, out _, out since)) return;
            }
            RefusedThings.TakeMadeBy(made!, since);
            CastLedger<Attack>.EndAll(_made.MadeBy(made!, since), _end, _failed);
        }

        /// <summary>This maker is root, or comes from it.</summary>
        internal static bool ComesFrom(object? maker, object root) => _made.ComesFrom(maker, root);

        // Not while they are being set up.
        internal static void EndLate()
        {
            if (_late.Count > 0) CastLedger<Attack>.EndAll(_late, _end, _failed);
        }

        private static readonly Action<Attack> _end = End;
        private static readonly Action<Exception> _failed =
            e => ThrottledLog.Info("refused-end-failed", "[Shots] what a refused cast had made could not be taken back: " + e);

#if DEBUG
        internal static readonly HashSet<Attack> Gone = new HashSet<Attack>(); // taken back, for refused-after-stand

        /// <summary>The press that the attack is booked on, for refused-after-stand.</summary>
        internal static bool TryPress(Attack attack, out ushort press) => _made.TryCast(attack, out _, out _, out press, out _);
#endif

        private static void End(Attack attack)
        {
            if (attack == null || !_made.TryGet(attack, out int slot, out string arcana, out float at)) return;
            var wizards = GameController.playerScripts;
            var wizard = wizards != null && slot < wizards.Length ? wizards[slot] : null;
            if (wizard == null) return;
            var root = RootOf(attack.transform, wizard.skillCategory);
            if (root == null || !root.activeSelf) return;
            var shot = root.GetComponent<Projectile>();
            var entity = root.GetComponent<Entity>();
            if (shot != null && !ShotTakeBack.IsStillThere(shot, wizard)) return;
            // The host has named it, so its wizard did cast it.
            if (shot == null && entity != null && (entity is Enemy || entity is Destructible || EnemyStateSync.HasId(entity))) return;
            if (shot != null && (ShotTakeBack.IsEnding(shot) || LateShots.IsDropped(shot))) return; // LateShots has seen to it
            var thing = root.GetComponent<MonoBehaviour>();
            if (thing == null) return;
#if DEBUG
            Gone.Add(attack);
#endif
            if (SyncRecorder.On) SyncRecorder.ThingTakenBack(slot, root.name.Replace("(Clone)", ""), arcana.Substring(arcana.IndexOf('/') + 1), Time.unscaledTime - at, true);
            ThrottledLog.Info("refused-attack " + root.name, $"[Shots] P{slot}: {root.name} goes out with what the refused cast had made");
            foreach (var part in root.GetComponents<MonoBehaviour>()) RefusedSounds.GoesOut(slot, part);
            if (shot != null) ShotTakeBack.NeverWas(shot);
            else if (entity != null)
            {
                WizardHelpers.NeverWas(entity);
                CastThings.End(entity);
            }
            else
            {
                // Switched off and not destroyed: one of a pool is handed out again.
                foreach (var part in root.GetComponents<MonoBehaviour>()) CastThings.Quiet(part);
                if (thing is MeteorStrike meteor) meteor.Reset();
                // It switches its box off as well. With the box on, its next use takes itself for one that still strikes, and nobody ends that: the box stayed where it was and struck
                // whoever came into it, until the next floor (moments-1 2027-01-02_01-33-23, a stroke of Whirlpool on both guests).
                else if (root.GetComponent<AttackGeneric>() is AttackGeneric area && area != null) area.Reset();
                // A burst destroys itself from its Start on: one that was switched off before would stay in the scene.
                else if (thing is ElementalBurst && !IsPooled(root)) CastThings.End(thing);
                else root.SetActive(false);
            }
        }

        // The thing that the attack is a part of: what was made as one. null = none, or the wizard itself.
        private static GameObject? RootOf(Transform part, string category)
        {
            for (Transform? at = part; at != null; at = at.parent)
            {
                if (at.GetComponent<Player>() != null) return null;
                if (at.name.Contains("(Clone)") || at.name.EndsWith(category, StringComparison.Ordinal))
                {
                    // Not a thing that is a part of something of the level (REVIEW-450, R1).
                    var parent = at.parent;
                    var level = Level.levelContainer;
                    return parent != null && level != null && parent != level.transform && parent.IsChildOf(level.transform) ? null : at.gameObject;
                }
            }
            return null;
        }

        private static HashSet<GameObject>? _poolItems; // built once a scene: the pools are fixed after loading

#if DEBUG
        /// <summary>For StoredBoxes: everything in the pools of this scene.</summary>
        internal static IEnumerable<GameObject> Stored(GameObject any)
        {
            IsPooled(any);
            return _poolItems != null ? (IEnumerable<GameObject>)_poolItems : new GameObject[0];
        }
#endif

        private static bool IsPooled(GameObject thing)
        {
            if (_poolItems == null)
            {
                var pools = PoolManager.pools;
                if (pools == null) return false;
                _poolItems = new HashSet<GameObject>();
                foreach (var pool in pools._dict.Values)
                {
                    if (!_items.TryGetValue(pool.GetType(), out var field)) _items[pool.GetType()] = field = AccessTools.Field(pool.GetType(), "items");
                    if (!(field?.GetValue(pool) is IEnumerable items)) continue;
                    foreach (var item in items)
                        if (item is Component one && one != null) _poolItems.Add(one.gameObject);
                }
            }
            for (Transform? at = thing.transform; at != null; at = at.parent)
                if (_poolItems.Contains(at.gameObject)) return true;
            return false;
        }
    }
}
