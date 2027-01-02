using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Blows at things of a wizard that have health and no id: his wards (WardHealth) and likenesses of ice (IceDecoys). What such a blow does is the host's,
    // and so are its number and the heavy sound of a critical one, as over an enemy (HitNumbers): each screen showed those of its own copy of the attack,
    // which rolls for itself, so a guest saw another number, one over a ward that had lost nothing, or none.
    // Spark, sound and red flash of a blow that meets the thing here show at once; those of one that only the host saw come with its word (as HitLooks).
    [ModFeature]
    internal static class ThingHits
    {
        internal sealed class One
        {
            public Health Health = null!;
            public bool IsOver; // guest: it has fallen on the host
            public readonly List<HitNumber> Numbers = new List<HitNumber>(1); // host: since the last Take
            public readonly List<ushort> Looks = new List<ushort>(1);         // host: the same
            public bool Struck => Numbers.Count + Looks.Count > 0;

            /// <summary>Host: the blows since the last time, for the message.</summary>
            internal Blows Take()
            {
                bool counts = Numbers.Count > 0 && !Numbers[0].Blank && !Numbers[0].Guard; // neither thing guards itself
                var blows = new Blows { HasNumber = counts, Number = counts ? Numbers[0] : default, Looks = Looks.Count > 0 ? new List<ushort>(Looks) : null };
                Forget();
                return blows;
            }

            internal void Forget()
            {
                Numbers.Clear();
                Looks.Clear();
            }
        }

        // Guest: the host's blow, which this screen's copy of the attack may land a little later.
        private struct Waiting
        {
            public One On;
            public HitLook Look;
            public float Since, HeardAt; // in the real time and in the game's
            public int Id;     // of its health
            public Vector3 At; // it can go while the look waits
        }

        private const int MostWaiting = 64;

        private static readonly List<One> _here = new List<One>();
        private static readonly EarlyNews<Waiting> _looks = new EarlyNews<Waiting>(1f, MostWaiting); // guest
        private static readonly ShownHits _shown = new ShownHits(); // guest: blows that this screen has shown, by the health's object
#if DEBUG
        /// <summary>For the tests: the last number over such a thing on this screen, and how many there were; critical ones with a mark.</summary>
        internal static string LastNumber = "";
        internal static int Shown;
        /// <summary>Guest, for the tests: blows that only the host's copy landed, shown by its word.</summary>
        internal static int ShownForHost;

        private static void Note(HitNumber number)
        {
            LastNumber = number.Damage + (number.Critical ? "!" : "") + number.Color;
            Shown++;
        }
#endif

        private static bool IsGuest => NetManager.IsConnected && !NetManager.IsHost;

        private static void Init(BepInEx.Configuration.ConfigFile cfg) => Pump.Add(652, "blows at things", Tick); // after the news of both (651)

        // The game calls it right after it has shown the blow.
        private static void Patch(Harmony h) =>
            h.Patch(AccessTools.Method(typeof(Health), nameof(Health.AnnounceTakeDamageEvent)), prefix: new HarmonyMethod(typeof(ThingHits), nameof(BlowShown)));

        private static void OnSceneLoaded(string scene) => Clear();
        private static void OnSessionEnd() => Clear();

        private static void Clear()
        {
            _here.Clear();
            _looks.Clear();
            _shown.Clear();
        }

        /// <summary>From now on the numbers over it are the host's.</summary>
        internal static One Watch(Health health)
        {
            var one = new One { Health = health };
            _here.Add(one);
            return one;
        }

        internal static One? Of(Health health)
        {
            foreach (var one in _here)
                if (ReferenceEquals(one.Health, health)) return one;
            return null;
        }

        /// <summary>Whether this is the health of such a thing in a session.</summary>
        internal static bool Has(Health health) => _here.Count > 0 && NetManager.SessionActive && Of(health) != null;

        /// <summary>A blow at this thing here has this number.</summary>
        /// <returns>Whether it is shown.</returns>
        internal static bool Number(Health health, HitNumber number)
        {
            if (!NetManager.IsHost) return false; // it comes with the host's word
            if (Of(health) is One one) HitNumber.Sum(one.Numbers, number);
#if DEBUG
            if (!number.Blank && !number.Guard) Note(number);
#endif
            return true;
        }

        private static void BlowShown(Health __instance, AttackInfo givenAtkInfo)
        {
            if (_here.Count == 0 || !NetManager.SessionActive || !(Of(__instance) is One one)) return;
            var look = HitLooks.LookOf(__instance, givenAtkInfo);
            if (IsGuest) _shown.AddOnEnemy(__instance.GetInstanceID(), givenAtkInfo.showDamageEffect, look.FromStatus, Time.unscaledTime, element: look.Element);
            else if (givenAtkInfo.showDamageEffect && one.Looks.Count < BlowsWire.MostLooks) one.Looks.Add(look.Bits);
        }

        /// <summary>Guest: the host's blows at this one.</summary>
        internal static void Show(One on, Blows blows)
        {
            if (on.Health == null || Time.unscaledTime - blows.HeardAt > HitNumber.SeenSec) return; // it stood here only now: the blow is long past
            if (blows.HasNumber)
            {
                HitNumbers.ShowOver(on.Health, blows.Number, on.Health.GetInstanceID());
#if DEBUG
                Note(blows.Number);
#endif
            }
            if (blows.Looks == null) return;
            foreach (ushort look in blows.Looks)
            {
                var next = new Waiting { On = on, Look = HitLook.Of(look), Since = Time.unscaledTime, HeardAt = Time.time, Id = on.Health.GetInstanceID(), At = HitLooks.PlaceOf(on.Health) };
                if (!IsDone(next)) _looks.Add(next, Time.unscaledTime);
            }
        }

        private static readonly Func<Waiting, bool> Done = IsDone;

        private static void Tick()
        {
            if (_looks.Count > 0) _looks.Show(Time.unscaledTime, Done);
            for (int i = _here.Count - 1; i >= 0; i--)
                if (_here[i].Health == null) _here.RemoveAt(i);
        }

        // Shown here, by its own copy of the attack or now, also where one stood that has gone since.
        private static bool IsDone(Waiting next)
        {
            var health = next.On.Health;
            float now = Time.unscaledTime;
            if (_shown.TakeOnEnemy(next.Id, next.Look.FromStatus, now, out _, next.Look.Element))
            {
                if (next.Look.Critical) // left out then (HitEffects)
                {
                    if (health != null) HitLooks.PlayCritical(health);
                    else HitLooks.PlayCritical(next.At);
                }
                return true;
            }
            if (health != null && !next.On.IsOver && OwnActionPrediction.Played.Waited(next.Since, now) < HitLooks.WaitSec) return false; // nothing meets a fallen one any more
#if DEBUG
            ShownForHost++;
#endif
            LateBlows.ShownByWord(next.Id, true, next.Look, next.HeardAt);
            if (health != null) HitLooks.Show(health, next.Look, health.flashRedOnHit);
            else HitLooks.Show(next.At, next.Look); // no body to flash
            return true;
        }
    }
}
