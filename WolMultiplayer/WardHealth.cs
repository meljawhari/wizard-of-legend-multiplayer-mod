using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The six wards have health of their own (50) and a bar over them. What strikes at the ground hurts them: enemies in co-op, the other wizards too in
    // versus. (Their hurt box lies on a layer that no ordinary attack box touches, but their AllyFloorContact does.) Every screen counted the blows
    // at its own copy, so a ward could fall on one screen and go on pulsing on another, and its bar could say something else. Read in the game, never seen.
    // Now the host's count holds. A guest's ward shows a blow, but neither loses health of it nor falls; the host says what is left, and with it the
    // number of the blow and how it looked (ThingHits).
    [ModFeature]
    internal static class WardHealth
    {
        private sealed class One
        {
            public Ward It = null!;
            public Health Health = null!;
            public ThingHits.One Hits = null!;
            public int Left; // host: what the guests know; guest: what the host said
        }

        private static readonly AccessTools.FieldRef<Ward, Health> HealthOf = AccessTools.FieldRefAccess<Ward, Health>("health");
        private static readonly AccessTools.FieldRef<Ward, Attack> AttackOf = AccessTools.FieldRefAccess<Ward, Attack>("attack");

        private static readonly List<One> _here = new List<One>();
        private static readonly EarlyNews<WardLeft> _news = new EarlyNews<WardLeft>(); // it can be struck before the guest's stands there
        private static BoolVarStatMod _survive = null!;

        private static bool IsGuest => NetManager.IsConnected && !NetManager.IsHost;

        private static void Init(BepInEx.Configuration.ConfigFile cfg)
        {
            NetManager.Handle(MsgType.WardHealth, (from, data) =>
            {
                var news = WardHealthWire.Read(data);
                news.Blows.HeardAt = Time.unscaledTime;
                _news.Add(news, Time.time);
            });
            Pump.Add(651, "health of wards", Tick);
        }

        private static void Patch(Harmony h)
        {
            _survive = new BoolVarStatMod("WolMpHostBreaksWards", true, 0);
            h.Patch(AccessTools.DeclaredMethod(typeof(Ward), "Start"), postfix: new HarmonyMethod(typeof(WardHealth), nameof(Appeared))); // each kind calls it
        }

        private static void OnSceneLoaded(string scene) => Clear();
        private static void OnSessionEnd() => Clear();

        private static void Clear()
        {
            _here.Clear();
            _news.Clear();
        }

        private static void Appeared(Ward __instance)
        {
            if (!NetManager.SessionActive) return;
            var health = HealthOf(__instance);
            if (health == null) return;
            _here.Add(new One { It = __instance, Health = health, Left = health.CurrentHealthValue, Hits = ThingHits.Watch(health) });
            if (IsGuest) health.deathProof.AddMod(_survive);
        }

        /// <summary>Guest: the ward was made for it when it came back, with so much health left (StandingThings).</summary>
        internal static void CameBack(MonoBehaviour thing, float health)
        {
            foreach (var one in _here)
                if (ReferenceEquals(one.It, thing)) one.Left = Mathf.CeilToInt(health);
        }

        private static int OwnerOf(Ward ward)
        {
            var attack = AttackOf(ward);
            string? category = attack != null && attack.atkInfo != null ? attack.atkInfo.skillCategory : null;
            foreach (var wizard in GameController.playerScripts)
                if (wizard != null && category != null && wizard.skillCategory == category) return wizard.playerID;
            return -1;
        }

        private static readonly Func<WardLeft, bool> Follows = Follow;
        private static readonly Action<WardLeft> IsLost = news =>
            ThrottledLog.Info("ward-health", $"[Ward] one of P{news.Owner} has {news.Health} left on the host and is not here at ({news.X:F1}, {news.Y:F1})", burst: 5);

        private static void Tick()
        {
            if (_news.Count > 0) _news.Show(Time.time, Follows, IsLost);
            for (int i = _here.Count - 1; i >= 0; i--)
            {
                var one = _here[i];
                if (one.It == null || one.Health == null)
                {
                    _here.RemoveAt(i);
                    continue;
                }
                if (IsGuest && one.Health.CurrentHealthValue != one.Left) one.Health.CurrentHealthValue = one.Left; // a blow that only this screen saw, or that the host has yet to speak of
            }
        }

        /// <summary>Host: the game has just added up the numbers of this frame, and those over wards go out with the health (HitNumbers).</summary>
        internal static void FrameOver()
        {
            if (_here.Count == 0 || !NetManager.IsHost || !NetManager.SessionActive) return;
            foreach (var one in _here)
            {
                if (one.It == null || one.Health == null) continue;
                int now = one.Health.CurrentHealthValue;
                if (now == one.Left && !one.Hits.Struck) continue;
                one.Left = now;
                Tell(one, now);
            }
        }

        private static void Tell(One one, int left)
        {
            var blows = one.Hits.Take();
            int owner = OwnerOf(one.It);
            if (owner < 0) return;
            Vector2 at = one.It.transform.position;
            NetManager.SendMsg(MsgType.WardHealth, WardHealthWire.Write(new WardLeft
            {
                Owner = (byte)owner, X = at.x, Y = at.y, Number = AttackDice.SeedOf(one.It), Health = WireFit.UShort("health of a ward", left), Blows = blows
            }));
        }

        // False: not yet.
        private static bool Follow(WardLeft news)
        {
            var wards = new List<One>();
            var places = new List<DecoyChoice.One>();
            foreach (var one in _here)
            {
                int owner = one.It == null ? -1 : OwnerOf(one.It);
                if (owner < 0) continue;
                Vector2 at = one.It!.transform.position;
                wards.Add(one);
                places.Add(new DecoyChoice.One { Owner = (byte)owner, X = at.x, Y = at.y, Number = AttackDice.SeedOf(one.It) });
            }
            int found = DecoyChoice.Find(places, new DecoyFell { Owner = news.Owner, X = news.X, Y = news.Y, Number = news.Number });
            if (found < 0) return false;
            var it = wards[found];
            it.Left = news.Health;
            if (it.Left == 0) it.Health.deathProof.RemoveMod(_survive.ID);
            it.Health.CurrentHealthValue = it.Left; // at 0 its own FixedUpdate lets it fall
            it.Hits.IsOver = it.Left == 0;
            ThingHits.Show(it.Hits, news.Blows);
            return true;
        }
    }
}
