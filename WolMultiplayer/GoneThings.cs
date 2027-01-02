using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // A static list that names a shot, an enemy or a cast keeps it in memory with all that hangs on it, also when the game has destroyed it. Most lists let go
    // when the next one comes; those that only a level load emptied grew for as long as a level lasts, and a match in versus is one level: 350 MB in AttackDice after half an
    // hour (soak-versus-4p 2026-12-29_07-31-13). They are looked through here, one list at a time, each every 30 seconds. PatchCheck (Held.cs) wants a row in coverage/held.tsv
    // for every such list of the mod.
    [ModFeature]
    internal static class GoneThings
    {
        private static readonly GoneSweep _sweep = new GoneSweep();
        private static readonly Dictionary<Type, FieldInfo?> _states = new Dictionary<Type, FieldInfo?>(), _starters = new Dictionary<Type, FieldInfo?>(), _parents = new Dictionary<Type, FieldInfo?>();
        private static int _told;

        private static void Init(BepInEx.Configuration.ConfigFile cfg) => Pump.Add(961, "gone things", Tick);

        // From a feature's Patch, not Init: these name things of the game.
        internal static void Sweep<TKey, T>(Dictionary<TKey, T> all, Func<TKey, T, bool> isGone) => _sweep.Add(all, isGone);
        internal static void Sweep<T>(HashSet<T> all, Func<T, bool> isGone) => _sweep.Add(all, isGone);
        internal static void Sweep<T>(List<T> all, Func<T, bool> isGone) => _sweep.Add(all, isGone);

        // An arena makes all wizards anew for each round and loads no scene, so what a scene load lets go of stayed for a whole match. Late words about a wizard, and casts that
        // outlive it, are over by then. One feature a frame.
        internal const float AfterAWizardSec = 40f;
        internal const float AtTheLatestSec = 120f; // where round follows round sooner than that
        private static float _forgetAt, _firstWent; // 0: no wizard has gone
        private static int _forgetNext;
        private static bool _wentMeanwhile; // while a round was under way
        private static readonly System.Diagnostics.Stopwatch _watch = new System.Diagnostics.Stopwatch();
        internal static float LongestMs { get; private set; } // of one frame's part, but for the first round, which compiles it
        internal static int Rounds { get; private set; }
        internal static int Parts { get; private set; } // of all rounds but the first
        internal static int LongParts { get; private set; } // over a millisecond
        internal static string Longest { get; private set; } = ""; // whose part it was

        private static void WatchWizards(Harmony h) => h.Patch(AccessTools.DeclaredMethod(typeof(Player), nameof(Player.OnDestroy)), postfix: new HarmonyMethod(typeof(GoneThings), nameof(WizardGoes)));

        private static void Patch(Harmony h)
        {
            WatchWizards(h);
            // The orb names whom it healed last, and is of a pool. It reads that only in this method, right after it has written it (PatchCheck, HitHistory.cs).
            h.Patch(AccessTools.DeclaredMethod(typeof(HealthPowerup), nameof(HealthPowerup.OnTriggerEnter2D)), postfix: new HarmonyMethod(typeof(GoneThings), nameof(Healed)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Arcana), nameof(Arcana.InitCardSettings)), postfix: new HarmonyMethod(typeof(GoneThings), nameof(CardIsMade)));
        }

        // A card (Arcana) names whose it was and is of a pool. Nothing ever reads that, and one of a summoner's orbs, long gone, kept two wizards through it
        // (memory-floors 2027-01-01_06-33-17).
        private static void CardIsMade(ref Entity? ___entityScript)
        {
            if (NetManager.SessionActive) ___entityScript = null;
        }

        private static void Healed(ref Player? ___player)
        {
            if (NetManager.SessionActive) ___player = null;
        }

        private static void WizardGoes()
        {
            if (!NetManager.IsConnected && !NetManager.IsHost) return;
            float now = Time.unscaledTime;
            if (_forgetAt == 0f || _forgetNext > 0) _firstWent = now; // of the next round
            if (_forgetNext > 0) _wentMeanwhile = true;
            else _forgetAt = Mathf.Min(now + AfterAWizardSec, _firstWent + AtTheLatestSec);
        }

        private static void OnSessionEnd()
        {
            _forgetAt = _firstWent = 0f;
            _forgetNext = 0;
            _wentMeanwhile = false;
            LongestMs = 0f;
            Longest = "";
            Rounds = Parts = LongParts = 0;
        }

        private static void ForgetStep()
        {
            if (!NetManager.IsConnected && !NetManager.IsHost || _forgetAt == 0f || Time.unscaledTime < _forgetAt) return;
            int part = _forgetNext++;
#if DEBUG
            Diagnostics.ThreadClock.Measure();
            double from = Diagnostics.ThreadClock.NowMs;
#endif
            _watch.Reset();
            _watch.Start();
            bool more = ModFeatures.RaiseForgetGone(part);
            _watch.Stop();
            if (Rounds > 0)
            {
                float ms = (float)_watch.Elapsed.TotalMilliseconds;
#if DEBUG
                ms = (float)(Diagnostics.ThreadClock.NowMs - from); // without the time of other programs
#endif
                if (ms > LongestMs)
                {
                    LongestMs = ms;
                    Longest = ModFeatures.ForgetsGone(part);
                }
                Parts++;
                if (ms > 1f) LongParts++;
            }
            if (more) return;
            Rounds++;
            _forgetNext = 0;
            _forgetAt = _wentMeanwhile ? _firstWent + AfterAWizardSec : 0f;
            _wentMeanwhile = false;
            ThrottledLog.Info("gone-wizards", $"[Memory] let go of what went with a wizard, round {Rounds}; at most {LongestMs:F2} ms in a frame{(Longest == "" ? "" : $" ({Longest})")}");
        }

        private static void Tick()
        {
            ForgetStep();
            _sweep.Step(Time.unscaledTime);
            if (_sweep.LetGo == _told) return;
            ThrottledLog.Info("gone-things", $"[Memory] let go of {_sweep.LetGo} destroyed things so far, {_sweep.LetGo - _told} of them now");
            _told = _sweep.LetGo;
        }

        /// <summary>Takes out each whose key is gone.</summary>
        internal static void LetGoOf<TKey, T>(Dictionary<TKey, T> all)
        {
            List<TKey>? over = null;
            foreach (var one in all)
                if (IsGone(one.Key!)) (over ??= new List<TKey>()).Add(one.Key);
            if (over != null) foreach (var key in over) all.Remove(key);
        }

        /// <summary>Whether nothing can come of it any more: destroyed itself, or the cast, state or running step of somebody destroyed, or a step that has ended.</summary>
        internal static bool IsGone(object thing)
        {
            if (thing is UnityEngine.Object it) return it == null;
            if (thing is Player.SkillState cast) return WasDestroyed(cast.parent);
            if (thing is Item item) return WasDestroyed(item.parentPlayer) || WasDestroyed(item.parentEntity);
            var type = thing.GetType();
            // A coroutine of the game: -1 once it has ended.
            if (FieldOf(_states, type, "$PC") is FieldInfo step)
                return step.GetValue(thing) is int at && at == -1 || FieldOf(_starters, type, "$this")?.GetValue(thing) is object starter && IsGone(starter);
            return WasDestroyed(FieldOf(_parents, type, "parent")?.GetValue(thing) as UnityEngine.Object); // an enemy's state
        }

        // Not one that never was: an item on a shelf has no wizard.
        private static bool WasDestroyed(UnityEngine.Object? it) => it is object && it == null;

        private static FieldInfo? FieldOf(Dictionary<Type, FieldInfo?> known, Type type, string name)
        {
            if (known.TryGetValue(type, out var field)) return field;
            for (var at = type; at != null && field == null; at = at.BaseType) field = at.GetField(name, AccessTools.all); // AccessTools.Field complains in the log if there is none
            return known[type] = field;
        }

        // The game's last burst, explosion, stream and whip. Each is written down as it is made, read in that method alone (PatchCheck, HitHistory.cs), and then named until the next one
        // comes: destroyed with its floor, it kept the wizards of that floor in memory through its attack (memory-floors 2027-01-01_06-13-04).
        private static void LetGoOfTheLastOnes()
        {
            if (FlameBurst.tempBurst == null) FlameBurst.tempBurst = null;
            if (FireExplosion.currentExplosion == null) FireExplosion.currentExplosion = null;
            if (LightningStream.tempStream == null) LightningStream.tempStream = null;
            if (ShockWhip.tempShock == null) ShockWhip.tempShock = null;
        }

        // What a run notes of each player names the arcana that it looked at last as it began, and with it the wizard of that time. In versus that were the two of the match's first round
        // in every run (memory-rounds, "met nowhere"). It is read only while it is written (PlayerRunData.Init).
        private static void LetGoOfTheLast()
        {
            if (RunData.prdDict != null)
                foreach (var notes in RunData.prdDict.Values)
                    if (notes.tempSkillState is object arcana && IsGone(arcana)) notes.tempSkillState = null;
            LetGoOfTheLastOnes();
        }

#if DEBUG
        /// <summary>memory-floors and memory-rounds put a destroyed one into each.</summary>
        internal static void NameGoneOnes(Func<Type, UnityEngine.Object> destroyed)
        {
            FlameBurst.tempBurst = (FlameBurst)destroyed(typeof(FlameBurst));
            FireExplosion.currentExplosion = (FireExplosion)destroyed(typeof(FireExplosion));
            LightningStream.tempStream = (LightningStream)destroyed(typeof(LightningStream));
            ShockWhip.tempShock = (ShockWhip)destroyed(typeof(ShockWhip));
        }

        /// <summary>The same tests: which of those fields still name something destroyed.</summary>
        internal static string[] GoneOnesNamed()
        {
            var named = new List<string>();
            void Look(UnityEngine.Object? last, string field)
            {
                if (last is object && last == null) named.Add(field);
            }
            Look(FlameBurst.tempBurst, "FlameBurst.tempBurst");
            Look(FireExplosion.currentExplosion, "FireExplosion.currentExplosion");
            Look(LightningStream.tempStream, "LightningStream.tempStream");
            Look(ShockWhip.tempShock, "ShockWhip.tempShock");
            if (RunData.prdDict != null)
                foreach (var notes in RunData.prdDict)
                    if (notes.Value.tempSkillState is object arcana && IsGone(arcana)) named.Add("PlayerRunData.tempSkillState of " + notes.Key);
            int cards = 0;
            foreach (var card in Resources.FindObjectsOfTypeAll<Arcana>())
                if (card.entityScript is Entity it && it == null) cards++;
            if (cards > 0) named.Add($"Arcana.entityScript of {cards}");
            return named.ToArray();
        }
#endif

        // The original game's too: a wizard asks as well (Entity.Awake) and never stops, as Player.OnDisable and Player.OnDestroy leave out what Entity does there. So the game
        // alone keeps every wizard that it has made until it is closed. And the last ghost names the wizard that it followed.
        // The original game's: every level's small map (Minimap.Start) asks to be told of the next level and never stops, so each one stayed in memory with all that it
        // shows (166 MB in soak-coop-3p), and each dead one put one more mark on the new map.
        private static void ForgetGone()
        {
            if (NetManager.SessionActive) LetGoOfAll();
        }

        // By itself: whoever names TextManager has it load its fonts as the method is compiled, and outside a session that is nothing of ours (BUILDING, "Two things to know").
        private static void LetGoOfAll()
        {
            LetGoOfTheLast();
            LevelGenerator.levelGeneratedEventHandlers = (LevelGenerator.LevelGeneratedEventHandler)GoneSweep.Without(LevelGenerator.levelGeneratedEventHandlers,
                target => target is UnityEngine.Object it && it == null)!;
            GameController.previousPlayers?.RemoveAll(wizard => wizard == null); // those of the last level load, which only empties and fills it
            if (Ghost.currentGhost == null) Ghost.currentGhost = null; // Unity's null: one that is gone
            // Every wizard and enemy that ever wore something on its head, and never one taken out (Headgear.UpdateEquippedHeadgearList takes out the headgear only): 49 MB after
            // half an hour of co-op (soak-coop-3p 2026-12-30_08-35-52). It is asked only for the wearer of a headgear, and makes an entry where there is none.
            if (Headgear._equippedHeadgearList is { } wearers) LetGoOf(wearers);
            // Every text of every menu, and never one taken out: 224 more for each return to the hub, 1 to 2 MB (memory-floors 2026-12-29_22-47-12).
            if (TextManager.uiTextRefDict is System.Collections.IDictionary texts)
            {
                List<object>? over = null;
                foreach (object text in texts.Keys)
                    if (IsGone(text)) (over ??= new List<object>()).Add(text);
                if (over != null) foreach (object text in over) texts.Remove(text);
            }
        }
    }
}
