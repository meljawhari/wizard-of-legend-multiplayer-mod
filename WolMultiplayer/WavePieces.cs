using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Diagnostics;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // A wave comes up piece by piece, by its own clock. A blow that stops it on the host can find the guest's copy a piece further: an earth
    // rogue hit in the frame in which it dashed left a crack on two guests (playthrough-lightning 2026-12-28_12-22-49, 764.9 s). The news
    // of the blow says how many pieces had come up (EnemyStateEntry.Pieces), and a guest hides the rest, with their dust and crack. A sound
    // that has played stays. The same for every wave that an enemy's attack holds in a field, and for whoever ends a wave by the host's word.
    [ModFeature]
    internal static class WavePieces
    {
        private static readonly AccessTools.FieldRef<Wave, int> Up = AccessTools.FieldRefAccess<Wave, int>("wavesElapsed");
        private static readonly AccessTools.FieldRef<Wave, Transform[]> Pool = AccessTools.FieldRefAccess<Wave, Transform[]>("wavePoolTrans");
        private static readonly AccessTools.FieldRef<Wave, bool> Stopping = AccessTools.FieldRefAccess<Wave, bool>("stopSpawning");
        private static readonly AccessTools.FieldRef<Wave, string> Skill = AccessTools.FieldRefAccess<Wave, string>("waveSkillID");

        private static readonly AccessTools.FieldRef<Wave, Vector2> LastPlace = AccessTools.FieldRefAccess<Wave, Vector2>("lastWavePosition");
        private static readonly MethodInfo ComeUp = AccessTools.Method(typeof(Wave), "ActivateWave"); // virtual: that of the wave itself

        private const int MostWaves = 32;

        private struct Piece
        {
            public float At; // unscaled
            public List<EnemyStrikes.Echo> Came; // with it
        }

        // Guest: what came with each piece, by the piece's number. The waves of this level that have come up last.
        private static readonly List<KeyValuePair<Wave, Dictionary<int, Piece>>> _waves = new List<KeyValuePair<Wave, Dictionary<int, Piece>>>();
        private static readonly Dictionary<System.Type, FieldInfo[]> _waveFields = new Dictionary<System.Type, FieldInfo[]>();
        private static int _inside; // an override calls the one of its base

        private static bool IsGuest => NetManager.IsConnected && !NetManager.IsHost;

        private static IEnumerable<Action> PatchParts(Harmony h)
        {
            var before = new HarmonyMethod(typeof(WavePieces), nameof(ComesUp));
            var after = new HarmonyMethod(typeof(WavePieces), nameof(HasComeUp));
            foreach (var type in typeof(Wave).Assembly.GetTypes())
            {
                if (!typeof(Wave).IsAssignableFrom(type)) continue;
                var activate = AccessTools.DeclaredMethod(type, "ActivateWave");
                if (activate != null) yield return () => h.Patch(activate, prefix: before, finalizer: after);
            }
        }

        // The waves of the old scene are gone, and what came with their pieces.
        private static void ForgetGone() => _waves.RemoveAll(one => one.Key == null);

        private static void OnSessionEnd()
        {
            _waves.Clear();
            _inside = 0;
        }

        private struct Noting
        {
            public bool Entered, Outermost, Listened;
            public int From;
        }

        private static void ComesUp(out Noting __state)
        {
            __state = default(Noting);
            if (!IsGuest) return;
            __state.Entered = true;
            __state.Outermost = _inside++ == 0;
            if (__state.Outermost) __state.From = EnemyStrikes.NoteBegins(out __state.Listened);
        }

        private static void HasComeUp(Wave __instance, Noting __state)
        {
            if (!__state.Entered) return;
            if (_inside > 0) _inside--;
            if (!__state.Outermost) return;
            var came = EnemyStrikes.NoteEnds(__state.From, __state.Listened);
            var pieces = PiecesOf(__instance);
            if (pieces == null)
            {
                _waves.RemoveAll(one => one.Key == null);
                if (_waves.Count >= MostWaves) _waves.RemoveAt(0);
                _waves.Add(new KeyValuePair<Wave, Dictionary<int, Piece>>(__instance, pieces = new Dictionary<int, Piece>()));
            }
            pieces[Up(__instance)] = new Piece { At = Time.unscaledTime, Came = came };
        }

        private static Dictionary<int, Piece>? PiecesOf(Wave wave)
        {
            for (int i = _waves.Count - 1; i >= 0; i--)
                if (ReferenceEquals(_waves[i].Key, wave)) return _waves[i].Value;
            return null;
        }

        /// <summary>The wave that this state of an enemy has made and keeps, null if it makes none.</summary>
        internal static Wave? Of(IState? state)
        {
            if (state == null) return null;
            var kind = state.GetType();
            if (!_waveFields.TryGetValue(kind, out var fields))
            {
                var found = new List<FieldInfo>();
                for (var type = kind; type != null && type != typeof(object); type = type.BaseType)
                    foreach (var field in AccessTools.GetDeclaredFields(type))
                        if (!field.IsStatic && typeof(Wave).IsAssignableFrom(field.FieldType)) found.Add(field);
                _waveFields[kind] = fields = found.ToArray();
            }
            foreach (var field in fields)
                if (field.GetValue(state) is Wave wave && wave != null) return wave;
            return null;
        }

        /// <summary>Host: how many pieces of the wave of this state have come up.</summary>
        internal static byte CameUp(IState? state) => Of(state) is Wave wave ? WireFit.Byte("pieces of a wave", Up(wave)) : (byte)0;

        /// <summary>Guest: how many pieces the host's wave had more than this one. 0 if none can come up here any more.</summary>
        internal static int Owed(Wave wave, int pieces) =>
            Pool(wave) == null || Stopping(wave) || pieces >= byte.MaxValue ? 0 : Math.Max(0, Math.Min(pieces, wave.wavePoolSize) - Up(wave));

        /// <summary>
        /// Guest: the enemy is put to the end of its way, and its wave has laid fewer pieces there than the host's: a flame rogue's rush that was cut short here left up to eight fires less, and they hurt.
        /// So the others come up now, along the way that is left. body: what the wave follows, at the end of its way already.
        /// </summary>
        internal static void LayOwed(Wave wave, int pieces, Transform body)
        {
            int up = Up(wave), owed = Owed(wave, pieces);
            if (!IsGuest || owed <= 0 || wave.spawnTransform != body) return;
            Vector3 end = body.position, from = up > 0 ? (Vector3)LastPlace(wave) : wave.transform.position;
            from.z = end.z;
            try
            {
                for (int i = 1; i <= owed; i++)
                {
                    body.position = Vector3.Lerp(from, end, i / (owed + 0.5f)); // the host's last one came up a little before the end
                    ComeUp.Invoke(wave, null);
                }
            }
            finally { body.position = end; }
            ThrottledLog.Info("wave-owed", $"[EnemySync] A wave of {Skill(wave)} lacked {owed} of {pieces} pieces here as the host's ended: they come up now");
        }

        /// <summary>Guest: the attack was stopped here as on the host. A wave that goes on there, as most of a boss's, is left alone.</summary>
        internal static void HideIfStopped(Wave? wave, int pieces)
        {
            if (wave != null && Stopping(wave)) HideBeyond(wave, pieces);
        }

        /// <summary>Guest: the host's wave ended with this many pieces up (Wave.wavesElapsed). What came up here after them goes.</summary>
        internal static void HideBeyond(Wave wave, int pieces)
        {
            if (!IsGuest || wave == null || pieces >= byte.MaxValue) return;
            var pool = Pool(wave);
            int up = Up(wave);
            if (pool == null || pool.Length == 0 || up <= pieces) return;
            var came = PiecesOf(wave);
            // The pool is used round: of more than it holds only the last ones are still there.
            for (int i = Mathf.Max(pieces + 1, up - pool.Length + 1); i <= up; i++) Hide(wave, pool, came, i);
            ThrottledLog.Info("wave-pieces", $"[EnemySync] A wave of {Skill(wave)} came up further here than on the host: {pieces} of {up} pieces stay");
        }

        /// <summary>Guest: the host's wave left out this one of its pieces (WaveGaps).</summary>
        internal static void HideOne(Wave wave, int nth)
        {
            var pool = Pool(wave);
            if (IsGuest && pool != null && nth > Up(wave) - pool.Length && nth <= Up(wave)) Hide(wave, pool, PiecesOf(wave), nth);
        }

        private static void Hide(Wave wave, Transform[] pool, Dictionary<int, Piece>? came, int nth)
        {
            var piece = pool[nth % pool.Length];
            if (piece == null || !piece.gameObject.activeSelf) return;
            Piece noted = default(Piece);
            bool known = came != null && came.TryGetValue(nth, out noted);
            if (SyncRecorder.On) SyncRecorder.StrikeTakenBack(piece, Skill(wave) ?? "", known ? Time.unscaledTime - noted.At : 0f);
            piece.gameObject.SetActive(false);
            if (known) EnemyStrikes.GoOut(noted.Came!);
#if DEBUG
            HiddenPieces++;
            AutoTest.GoneLook.At(piece, piece.name);
#endif
        }

#if DEBUG
        internal static int HiddenPieces; // for attack-meets
#endif
    }
}
