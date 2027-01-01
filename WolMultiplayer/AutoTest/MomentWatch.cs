#if DEBUG
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Diagnostics;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // What this screen has to say after a moment, for MomentRule. Begin when all is calm, Take after each step.
    // Not in it: the hand of the next stroke. The host's word sets it with each cast (CastHands), so until then it may differ.
    internal static class MomentWatch
    {
        // Things without a blow of their own, which nothing else here counts.
        private static readonly Type[] Silent = { typeof(FrostBlock), typeof(GraspingEarthWave), typeof(GraspingEarth), typeof(VinePull) };
        private static readonly Type[] _kinds = RefusedThings.Kinds.Concat(Silent).Concat(new[] { typeof(Attack), typeof(Projectile), typeof(Entity) }).ToArray();
        private static readonly Dictionary<Type, bool> _counts = new Dictionary<Type, bool>(); // whether a type is one of those kinds

        private static bool _hooked, _on;
        private static readonly Player?[] _watched = new Player?[NetManager.MaxSlots];
        private static readonly HashSet<int> _there = new HashSet<int>();
        private static readonly List<Dictionary<string, string>> _before = new List<Dictionary<string, string>>(); // by slot

        // The one picture is as long after a long stun: 16 ms after one of 0.67 s it counted on that guest alone (moments-random-fight 2026-12-29_19-04-59, stretch 6, in every run of seed 1).
        private const float OnePictureSec = 0.1f;
        private const float OutOfStunSec = 0.25f; // from a stun to the signature that ended it, on a screen that shows the two apart

        // Since the last print
        private static float _since;
        private static readonly int[] _stuns = new int[NetManager.MaxSlots], _cutShort = new int[NetManager.MaxSlots]; // the second: those that a signature ended
        private static readonly float[] _stunnedAt = new float[NetManager.MaxSlots], _freeAt = new float[NetManager.MaxSlots]; // when its last stun began and ended
        private static readonly Dictionary<string, int>[] _casts = Enumerable.Range(0, NetManager.MaxSlots).Select(slot => new Dictionary<string, int>()).ToArray();
        internal static float SinceTheLastBlow => _blows.Count == 0 ? float.MaxValue : Time.unscaledTime - _blows[_blows.Count - 1].Value;
        private static readonly List<KeyValuePair<string, float>> _blows = new List<KeyValuePair<string, float>>(); // what, when
        private static readonly Dictionary<string, int> _struck = new Dictionary<string, int>();
        private static readonly List<string> _exceptions = new List<string>();

        /// <summary>The first call patches a few methods, which takes a long frame.</summary>
        internal static void Begin(string cell)
        {
            Hook();
            _on = true;
            _there.Clear();
            foreach (var one in InScene()) _there.Add(one.gameObject.GetInstanceID());
            _before.Clear();
            foreach (var wizard in Wizards())
            {
                if (wizard != null) Listen(wizard);
                _before.Add(wizard != null ? Compared(wizard) : new Dictionary<string, string>());
            }
            StartAnew();
            _longest = 0f;
            Plugin.Log.LogInfo($"[AUTOTEST] moment {cell} begins");
        }

        internal static void End() => _on = false;

        /// <summary>Foes that came after Begin and before the first deed: like those that were there, they are not left over from a cast.</summary>
        internal static void KnowFoes()
        {
            // In every frame until the first deed: from the enemies down, not from everything in the scene up.
            foreach (var enemy in SceneThings.All<Enemy>())
            {
                enemy.GetComponentsInChildren(false, _ofFoe);
                foreach (var one in _ofFoe)
                    if (one != null && Counts(one)) _there.Add(one.gameObject.GetInstanceID());
            }
            _ofFoe.Clear();
        }

        private static float _longest; // see MomentPrint.Stood

        /// <summary>Once in every frame of every screen.</summary>
        internal static void Frame(float sec) => _longest = Math.Max(_longest, sec);

        internal static MomentPrint Take()
        {
            var print = new MomentPrint { Stood = _longest };
            foreach (var wizard in Wizards())
            {
                if (wizard == null)
                {
                    print.Wizards.Add(new MomentPrint.OfWizard());
                    continue;
                }
                int slot = wizard.playerID;
                Vector2 at = wizard.transform.position;
                var one = new MomentPrint.OfWizard { State = PlayerStateSync.IsFree(wizard) ? MomentEnd.Free.ToString() : wizard.fsm.currentStateName, X = at.x, Y = at.y, Stuns = _stuns[slot], CutShort = _cutShort[slot] };
                foreach (var cast in _casts[slot]) one.Casts[cast.Key] = cast.Value;
                foreach (var number in Always(wizard)) one.Numbers[number.Key] = number.Value;
                var now = Compared(wizard);
                var before = slot < _before.Count ? _before[slot] : new Dictionary<string, string>();
                foreach (string key in now.Keys.Union(before.Keys))
                {
                    string value = now.TryGetValue(key, out string is_) ? is_ : "gone";
                    if (!before.TryGetValue(key, out string was) || was != value) one.Numbers[key] = value;
                }
                print.Wizards.Add(one);
            }
            var seen = new HashSet<int>();
            foreach (var one in InScene())
            {
                var go = one.gameObject;
                if (one is Player || _there.Contains(go.GetInstanceID()) || !seen.Add(go.GetInstanceID())) continue;
                var shot = go.GetComponentInParent<Projectile>();
                if (shot != null && ShotTakeBack.IsEnding(shot)) continue; // harmless, and plays its end
                Add(print.Things, $"{OwnerOf(go, shot)} {NameOf(go).Replace("(Clone)", "").Replace(Globals.generatedPostfix, "")}"); // the mod ends the names of a guest's copies so
            }
            float end = Time.unscaledTime;
            foreach (var blow in _blows) if (blow.Value >= _since) print.Blows.Add(new MomentPrint.Blow { What = blow.Key, From = blow.Value - _since, Ago = end - blow.Value });
            foreach (var struck in _struck) print.Struck[struck.Key] = struck.Value;
            print.AfterTheWord.AddRange(RefusedThings.AfterTheWord);
            print.Exceptions.AddRange(_exceptions);
            StartAnew();
            return print;
        }

        /// <summary>
        /// Blows count from this time on, the same moment on every screen. Each is ready at another time, and a minion that was left from the stretch before struck
        /// the knights in between: one guest had two blows less, though all screens had shown every one (moments-random 2026-12-29_04-32-57, stretch 15).
        /// </summary>
        internal static void BlowsFrom(float at) => _since = at;

        private static void StartAnew()
        {
            _since = Time.unscaledTime;
            Array.Clear(_stuns, 0, _stuns.Length);
            Array.Clear(_cutShort, 0, _cutShort.Length);
            foreach (var casts in _casts) casts.Clear();
            _blows.Clear();
            _struck.Clear();
            _exceptions.Clear();
            RefusedThings.AfterTheWord.Clear();
        }

        // By slot, null where nobody is. A fallen one is there, whether its object is switched on or not.
        private static IEnumerable<Player?> Wizards() => GameController.playerScripts.Select(p => p != null && (p.gameObject.activeInHierarchy || p.IsDead) ? p : null);

        private static void Add(Dictionary<string, int> all, string key)
        {
            all.TryGetValue(key, out int count);
            all[key] = count + 1;
        }

        // -- What happens --------------------------------------------------------------------------

        private static void Hook()
        {
            if (_hooked) return;
            _hooked = true;
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(MomentWatch), name);
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.PlayerHurtState), "OnEnter"), postfix: Own(nameof(Stunned)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.PlayerHurtState), "OnExit"), postfix: Own(nameof(StunOver)));
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(SyncRecorder), nameof(SyncRecorder.NumberShown)), postfix: Own(nameof(Shown)));
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(Health), "TakeDamage"), prefix: Own(nameof(BeforeBlow)), postfix: Own(nameof(Struck)));
            Application.logMessageReceived += (text, trace, type) =>
            {
                if (_on && type == LogType.Exception) _exceptions.Add(text);
            };
        }

        private static void Listen(Player wizard)
        {
            int slot = wizard.playerID;
            if (_watched[slot] == wizard) return;
            _watched[slot] = wizard;
            wizard.skillEnterEventHandlers += skill =>
            {
                if (!_on) return;
                Add(_casts[slot], skill.skillID);
                // The game begins a signature out of a stun. The guests can see that stun for a moment when the host's wizard had none, and stand free for
                // one picture between the two (moments 2026-12-28_12-33-32, shot.strike.blow.at-once-signature.host).
                if (skill.isUltimate && _stuns[slot] > 0 && (wizard.fsm.previousStateName == "Hurt" || Time.unscaledTime - _stunnedAt[slot] < OutOfStunSec
                    || _freeAt[slot] > _stunnedAt[slot] && Time.unscaledTime - _freeAt[slot] < OnePictureSec))
                {
                    _stuns[slot]--;
                    _cutShort[slot]++;
                }
            };
        }

        private static void Stunned(Player ___parent)
        {
            if (!_on) return;
            _stuns[___parent.playerID]++;
            _stunnedAt[___parent.playerID] = Time.unscaledTime;
        }

        private static void StunOver(Player ___parent)
        {
            if (_on) _freeAt[___parent.playerID] = Time.unscaledTime;
        }

        // The host's numbers, on every screen (HitNumbers).
        private static void Shown(HitNumber __0)
        {
            if (!_on) return;
            string whom = __0.IsWizard ? "w" + (__0.Target - HitNumber.Wizards) : "e" + __0.Target;
            _blows.Add(new KeyValuePair<string, float>($"{(__0.IsHeal ? "heal" : "blow")} of {(__0.Guard ? "guard" : __0.Damage.ToString(CultureInfo.InvariantCulture))}{(__0.Critical ? "!" : "")} on {whom}", Time.unscaledTime));
        }

        // What the game returns says only whether the blow killed.
        private static void BeforeBlow(Health __instance, out int __state) => __state = __instance.CurrentHealthValue + __instance.CurrentShieldValue;

        private static void Struck(Health __instance, AttackInfo __0, int __state)
        {
            if (!_on || __instance.CurrentHealthValue + __instance.CurrentShieldValue >= __state || !NetManager.IsHost || __0 == null || __instance.GetComponent<Enemy>() == null) return;
            Add(_struck, $"{RecordWriter.WizardOwner(__0.skillCategory, "") ?? "-"} {__0.skillID}");
        }

        // -- What is there; also for refused-sweep ---------------------------------------------------

        /// <summary>
        /// What strikes, flies or stands in the scene now. One look at all scripts, and then those of the kinds. A look for each of the hundred kinds took
        /// 0.13 s, in every frame in which a screen waited to be ready: 8 frames a second (refused-sweep-lightning 2026-12-28_05-55-05).
        /// </summary>
        internal static IEnumerable<Component> InScene()
        {
            foreach (var one in SceneThings.All<MonoBehaviour>())
                if (Counts(one)) yield return one;
        }

        private static readonly List<MonoBehaviour> _ofFoe = new List<MonoBehaviour>();

        private static bool Counts(Component one)
        {
            var type = one.GetType();
            if (!_counts.TryGetValue(type, out bool counts)) _counts[type] = counts = IsOfAKind(one);
            return counts && !IsKept(one);
        }

        private static readonly AccessTools.FieldRef<FrostWing, Animator> Spreads = AccessTools.FieldRefAccess<FrostWing, Animator>("anim");

        /// <summary>The one pair of wings that a wizard keeps after its first Frost Wing Dash, while they are not spread: nobody sees it. It lay there for the rest of a
        /// sweep and counted as left over (refused-sweep-water 2026-12-29_07-12-00).</summary>
        internal static bool IsKept(Component one)
        {
            if (!(one is FrostWing wings)) return false;
            var picture = Spreads(wings).GetCurrentAnimatorStateInfo(0);
            return !picture.IsName("Spread") || picture.normalizedTime >= 1f;
        }

        internal static bool IsOfAKind(Component one) => _kinds.Any(kind => kind.IsInstanceOfType(one));

        internal static string NameOf(GameObject go)
        {
            var parent = go.transform.parent;
            return parent != null && go.name.StartsWith("Attack", StringComparison.Ordinal) ? parent.name + "/" + go.name : go.name;
        }

        private static string OwnerOf(GameObject go, Projectile? shot)
        {
            var attack = go.GetComponentInChildren<Attack>();
            return RecordWriter.WizardOwner(attack != null ? attack.atkInfo?.skillCategory : null, "")
                ?? (shot != null && shot.parentEntity is Player wizard ? "w" + wizard.playerID : "-");
        }

        /// <summary>The wizard's numbers as they are with all changes, and what else a cast can leave on it.</summary>
        internal static Dictionary<string, string> Numbers(Player wizard)
        {
            var all = new Dictionary<string, string>();
            foreach (Component part in new Component[] { wizard, wizard.health, wizard.GetComponent<Movement>() })
            {
                if (part == null) continue;
                for (var type = part.GetType(); type != null && type != typeof(MonoBehaviour); type = type.BaseType)
                    foreach (var field in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                    {
                        if (!field.FieldType.Name.EndsWith("VarStat", StringComparison.Ordinal)
                            || field.Name.IndexOf("overdrive", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                        var stat = field.GetValue(part);
                        var value = stat?.GetType().GetProperty("ModifiedValue")?.GetValue(stat, null);
                        if (value != null) all[part.GetType().Name + "." + field.Name] = Convert.ToString(value, CultureInfo.InvariantCulture);
                    }
            }
            foreach (var arcana in wizard.assignedSkills)
                if (arcana != null && ArcanaMemory.TryRemembered(arcana, out float value)) all["what " + arcana.skillID + " remembers"] = value.ToString(CultureInfo.InvariantCulture);
            all["invulnerable"] = wizard.health.invulnerable.ToString();
            all[MomentRule.Layer] = wizard.gameObject.layer.ToString();
            var body = wizard.GetComponent<Rigidbody2D>();
            all[MomentRule.Kinematic] = body.isKinematic.ToString();
            all[MomentRule.Simulated] = body.simulated.ToString();
            all[MomentRule.Seen] = (wizard.spriteRenderer != null && wizard.spriteRenderer.enabled).ToString();
            all["state"] = PlayerStateSync.IsFree(wizard) ? "free" : wizard.fsm.currentStateName;
            all["burning-and-the-like"] = wizard.dotManager.ActiveDotCount.ToString();
            return all;
        }

        // Said only when it has changed.
        private static Dictionary<string, string> Compared(Player wizard)
        {
            var all = Numbers(wizard);
            all.Remove("state");
            all["signature ready"] = wizard.overdriveReady.ToString();
            all["relics"] = Wardrobe.Carried(wizard);
            all["outfit"] = wizard.outfitID;
            foreach (var arcana in wizard.assignedSkills)
            {
                if (arcana == null) continue;
                // Of a basic arcana it is the step of its combo.
                if (!arcana.isBasic && StatManager.GetSkillData(wizard.skillCategory, arcana.skillID) is StatData data) all["level of " + arcana.skillID] = data.currentLevel.ToString();
                if (arcana is Player.UseBuffSkill buff) all["buff " + arcana.skillID] = buff.buffIsActive.ToString();
            }
            return all;
        }

        private static IEnumerable<KeyValuePair<string, string>> Always(Player wizard)
        {
            yield return new KeyValuePair<string, string>("health", wizard.health.CurrentHealthValue.ToString());
            yield return new KeyValuePair<string, string>("shield", wizard.health.CurrentShieldValue.ToString());
            yield return new KeyValuePair<string, string>(MomentRule.Meter, MomentPrint.Text(wizard.OverdriveProgress));
            for (int i = 0; i < wizard.assignedSkills.Length; i++)
                if (wizard.assignedSkills[i] is Player.SkillState arcana && arcana.cooldownRef != null && !arcana.isUltimate)
                    yield return new KeyValuePair<string, string>(MomentRule.Cooldown + arcana.skillID, MomentPrint.Text(UntilFull(arcana)));
        }

        // Seconds until all of it is back. A number of charges would differ for the moment in which one comes back on one screen first.
        private static float UntilFull(Player.SkillState arcana)
        {
            var cooldown = arcana.cooldownRef;
            // An axe that circles: its cooldown is to come. So the time that it has left is compared too.
            var axes = OldAxes.Clocks(arcana).Where(clock => !ChaosStopwatch.Check(clock)).Select(ChaosStopwatch.GetRemainingTime).ToList();
            if (cooldown.Ready && axes.Count > 0) return axes.Min() + cooldown.MaxTime;
            if (!arcana.isChargeSkill && cooldown.Ready) return 0f;
            int missing = arcana.isChargeSkill ? cooldown.MaxChargeCount - cooldown.chargeCount : 1;
            if (missing <= 0) return 0f;
            return Mathf.Max(0f, ChaosStopwatch.GetRemainingTime(cooldown.remainingTimeStopwatchID)) + (missing - 1) * cooldown.MaxTime;
        }
    }
}
#endif
