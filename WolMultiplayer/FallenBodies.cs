using System.Collections.Generic;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The news of an enemy's death says once where its body is and how fast it slides. What happened to it after that nobody was told: a second blow, a body that ran into it, a leap that went on.
    // Of 17467 bodies in the runs of 29 and 30 December 2026 about 110 came to lie one to eight units from the host's, and phantom knights that hunted such an enemy ran on to it
    // (soak-coop-3p 2026-12-29_22-02-08, 1293.9 s: 295.3 on the host, 303.5 on both guests).
    // Now the host says for half a second where it is, and the guest's glides there if it is somewhere else.
    // The minions of a wizard or a summoner too: they burst up to 0.7 s after their death, and an earth minion that dies in its leap flies on until then. The guest's stood where it had died and
    // burst there, 2 to 6 units from the host's (rooms-earth-2 2026-12-30_00-09-10, 95.0 s; target-gone 22-56-17, 104.5 s). They are watched until they burst.
    [ModFeature]
    internal static class FallenBodies
    {
        private sealed class Lying
        {
            public ushort Id;
            public Entity Body = null!;
            public BodyNews News = null!;
        }

        private const float MinionBurstsSec = 1f;

        private static readonly List<Lying> _lying = new List<Lying>(); // host

        private static void Init(BepInEx.Configuration.ConfigFile cfg)
        {
            NetManager.Handle(MsgType.DeadBody, (from, data) => EnemyStateSync.BodyLiesAt(DeadBody.Read(data)));
            Pump.Add(311, "bodies of the dead", Tick); // the deaths are told at 310
        }

        /// <summary>Host: its death is told now.</summary>
        internal static void Watch(int id, Entity? body)
        {
            // A boss stands still by then, and a seeker is gone.
            if (!(body is Enemy || body is BasicMinion) || body is Boss || body.rigidbody2D == null) return;
            Vector2 at = body.transform.position, speed = body.rigidbody2D.velocity;
            _lying.Add(new Lying { Id = (ushort)id, Body = body, News = new BodyNews(Time.time, at.x, at.y, speed.x, speed.y, body is BasicMinion ? MinionBurstsSec : BodyNews.SlidesSec) });
        }

        private static void Tick()
        {
            if (_lying.Count == 0) return;
            if (!NetManager.IsHost || !NetManager.IsConnected) { _lying.Clear(); return; }
            for (int i = _lying.Count - 1; i >= 0; i--)
            {
                var one = _lying[i];
                if (one.Body != null && one.Body.rigidbody2D != null)
                {
                    Vector2 at = one.Body.transform.position, speed = one.Body.rigidbody2D.velocity;
                    if (one.News.IsDue(Time.time, at.x, at.y, speed.x, speed.y))
                    {
                        EnemyStateSync.HostTell(MsgType.DeadBody, new DeadBody { Id = one.Id, X = at.x, Y = at.y, SpeedX = speed.x, SpeedY = speed.y }.Write());
                    }
                    if (!one.News.IsOver) continue;
                }
                _lying.RemoveAt(i);
            }
        }

        private static void OnSceneLoaded(string scene) => _lying.Clear();
        private static void OnSessionEnd() => _lying.Clear();
    }
}
