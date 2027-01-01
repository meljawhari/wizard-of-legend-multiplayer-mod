#if DEBUG
using System;
using System.Collections.Generic;
using UnityEngine;

namespace WolMultiplayer.AutoTest
{
    /// <summary>
    /// Whether what the mod takes back on a guest is really gone. attack-meets counted what was made less what the mod said it had taken back, and the comparison lets
    /// off what is said to be taken back too: a strike that stayed on the screen would have passed both. So each is looked at once more in the frame after.
    /// </summary>
    [ModFeature]
    internal static class GoneLook
    {
        private struct Taken
        {
            public Component It;
            public string What;
            public int Frame;
        }

        private static readonly List<Taken> _taken = new List<Taken>();

        /// <summary>What was still there. A step that counts what is left counts these too.</summary>
        internal static readonly List<string> StillThere = new List<string>();

        private static void Init(BepInEx.Configuration.ConfigFile cfg) => Pump.Add(998, "gone look", Look);

        /// <summary>The mod has just taken this off the screen.</summary>
        internal static void At(Component it, string what) => _taken.Add(new Taken { It = it, What = what, Frame = Time.frameCount });

        /// <summary>The mod has just ended these, which came with a strike. All are of pools and can be used again at once, so they are looked at now.</summary>
        internal static void At(List<EnemyStrikes.Echo> echoes)
        {
            foreach (var echo in echoes)
                if (echo.From != null && IsThere(echo)) Note(echo.From.name);
        }

        private static bool IsThere(EnemyStrikes.Echo echo)
        {
            if (echo.From is CastingCircle circle) return circle.gameObject.activeSelf;
            if (echo.From is AudioSource sound) return sound.isPlaying && sound.clip == echo.Clip;
            foreach (var system in echo.From.GetComponentsInChildren<ParticleSystem>(true))
            {
                var all = new ParticleSystem.Particle[system.particleCount];
                int count = system.GetParticles(all);
                float ago = (Time.time - echo.When) * system.main.simulationSpeed;
                for (int i = 0; i < count; i++)
                    if (Network.LateAttack.CameWithIt(all[i].startLifetime - all[i].remainingLifetime, ago)) return true;
            }
            return false;
        }

        private static void Look()
        {
            for (int i = _taken.Count - 1; i >= 0; i--)
            {
                var one = _taken[i];
                if (Time.frameCount <= one.Frame) continue;
                _taken.RemoveAt(i);
                if (one.It != null && one.It.gameObject.activeInHierarchy) Note(one.What);
            }
        }

        private static void Note(string what)
        {
            StillThere.Add(what);
            Plugin.Log.LogWarning($"[AUTOTEST] {what} was taken back and is still there");
        }

        private static void OnSessionEnd()
        {
            _taken.Clear();
            StillThere.Clear();
        }
    }
}
#endif
