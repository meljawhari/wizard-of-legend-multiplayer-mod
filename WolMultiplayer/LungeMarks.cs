using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Guest: Chaos Lunge, the last boss's and in versus a wizard's, leaves a mark and sparks on a wizard that hurt it every 0.15 s for a second and a half.
    // Whoever comes back to the fight in that time, or loses the lunge in another way, never had the touch that begins them,
    // and was seen to lose health out of nothing. The host's news of these hits names the lunge, so they begin the marks too.
    // Not when the marks were here and are over: this screen can be a little ahead, above all that of the player who lunged, and then
    // the last hits are told after the end. The marks used to come back for 0.4 s, with their sound (spells-versus-chaos-guest 2026-12-27_23-32-38).
    // An enemy that a wizard's lunge touches is flung along with it, on a guest a moment later than on the host: the lunge had passed it by then, it caught
    // up with the lunge and was touched again. It had the marks twice, and every spark and number of them (spells-chaos 2026-12-28_06-16-24, 99.5 and
    // 194.7 s). So on a guest one lunge marks an enemy once. Whom a wizard's lunge has marked at all is the host's to say (ArcanaMeets).
    [ModFeature]
    internal static class LungeMarks
    {
        private const string BossLunge = "FinalBossSuperLunge", WizardLunge = "UseChaosLunge";
        private static readonly System.Type Marks = AccessTools.Inner(typeof(ChaosLunge), "ChaosLungeDotEffect");

        private static UnseenLunge[] _news = NewNews(); // by wizard, in unscaled time
        private static readonly ChaosDotEffect?[] _made = new ChaosDotEffect?[NetManager.MaxSlots];

        private static readonly MetOnce<ChaosLunge, Entity> _marked = new MetOnce<ChaosLunge, Entity>(); // guest

        private static void Patch(HarmonyLib.Harmony h)
        {
            h.Patch(AccessTools.DeclaredMethod(typeof(ChaosLunge), "SetVars"), postfix: new HarmonyMethod(typeof(LungeMarks), nameof(Thrown)));
        }

        private static void Thrown(ChaosLunge __instance) => _marked.Thrown(__instance);

        /// <summary>Guest: this lunge touches this one now, and has marked it before.</summary>
        internal static bool HasMarked(ChaosLunge lunge, Entity target) => target is Enemy && !_marked.First(lunge, target);

        private static readonly System.Reflection.FieldInfo LastNumber = AccessTools.Field(Marks, "seedValue");

        /// <summary>The number of the marks made last. The game calls them by it.</summary>
        internal static int Last => (int)LastNumber.GetValue(null);

        /// <summary>Takes them away again. False: they are over.</summary>
        internal static bool TakeBack(Entity target, int number)
        {
            string id = number.ToString();
            if (target.dotManager == null || !target.dotManager.HasDot(id)) return false;
            target.dotManager.RemoveDot(id);
            return true;
        }

        private static UnseenLunge[] NewNews()
        {
            var all = new UnseenLunge[NetManager.MaxSlots];
            for (int i = 0; i < all.Length; i++) all[i] = new UnseenLunge();
            return all;
        }

        private static void Init(BepInEx.Configuration.ConfigFile cfg) => Pump.Add(604, "marks of a lunge", () =>
        {
            NoteSeen();
            EndMarks();
        });

        private static void OnSceneLoaded(string scene) => Clear();
        // A match in versus makes its wizards anew for each round and loads no scene (GoneThings).
        private static void ForgetGone()
        {
            for (int slot = 0; slot < _made.Length; slot++)
                if (_made[slot] == null) _made[slot] = null; // Unity's null: one that is gone
            _marked.Forget(GoneThings.IsGone);
        }

        private static void OnSessionEnd() => Clear();

        private static void Clear()
        {
            _news = NewNews();
            _marked.Clear();
            System.Array.Clear(_made, 0, _made.Length);
        }

        internal static bool Has(Player wizard)
        {
            foreach (var effect in wizard.dotManager.dotDict.Values)
                if (effect is ChaosDotEffect) return true;
            return false;
        }

        private static void NoteSeen()
        {
            var wizards = GameController.playerScripts;
            if (wizards == null || !NetManager.IsConnected || NetManager.IsHost) return;
            for (int slot = 0; slot < _news.Length && slot < wizards.Length; slot++)
            {
                if (wizards[slot] == null || wizards[slot].dotManager == null) continue;
                foreach (var effect in wizards[slot].dotManager.dotDict.Values)
                    if (effect.GetType() == Marks && !ReferenceEquals(effect, _made[slot])) _news[slot].Seen(Time.unscaledTime);
            }
        }

        /// <summary>The host's hit on this wizard has just been shown.</summary>
        internal static void Hit(Player wizard, WizardHit hit, Entity? boss)
        {
            if (hit.Skill != BossLunge && hit.Skill != WizardLunge || wizard.dotManager == null || wizard.hurtBoxTransform == null) return;
#if DEBUG
            Told++;
#endif
            if (!_news[hit.Slot].Hit(Has(wizard), Time.unscaledTime)) return;
#if DEBUG
            Made++;
#endif
            _made[hit.Slot] = Begin(wizard, hit.Category, hit.Skill, hit.SkillLevel, boss);
            ThrottledLog.Info("lunge-marks", $"[WizardHit] P{hit.Slot} has the marks of a lunge that was not seen here");
        }

#if DEBUG
        internal static int Told; // the host's news of a hit by a lunge
        internal static int Made; // marks begun for a lunge that was not seen here
#endif

        // As ChaosLunge.OnTargetEntHit does it; the class is not public.
        internal static ChaosDotEffect Begin(Entity whom, string category, string skill, int level, Entity? by)
        {
            var marks = (ChaosDotEffect)AccessTools.Constructor(Marks,
                new[] { typeof(string), typeof(string), typeof(int), typeof(Entity), typeof(Entity) }).Invoke(new object?[] { category, skill, level, whom, by });
            whom.dotManager.AddDot(marks);
            return marks;
        }

        // They would last their full time from here on, but some of it was over.
        private static void EndMarks()
        {
            for (int slot = 0; slot < _made.Length; slot++)
            {
                var marks = _made[slot];
                if (marks == null || !_news[slot].IsOver(Time.unscaledTime)) continue;
                _made[slot] = null;
                marks.Stop(); // the game takes them away in its next frame
            }
        }
    }
}
