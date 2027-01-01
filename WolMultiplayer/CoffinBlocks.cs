using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // A super coffin throws rows of blocks that hop on, 2.5 units at a time, each from where it really came down. What stands in the way pushes a
    // block aside, and a row ends where the way is no longer free. In enemies-super-1 2026-12-28_03-12-33, 63.1 s, the guests' coffin stood
    // 0.01 units beside the host's: the host's middle row met something and ended there, the guests' slid by and went on for seven more blows that
    // hurt nobody. The other way round a wizard would be hurt by blocks that its screen does not show.
    // So the host says where each block comes down and whether that was its last hop. A guest's comes down there too. If the word is
    // not here yet it hops on and is put right in flight, but one that would end here waits for it: once over, it could not go on.
    // Each is told apart by the seed of its dice (AttackDice).
    // Which way a row goes the coffin picks as it throws, half a second after its attack has begun, by whom it is after at that moment. A guest's still knew the wizard before, or saw
    // him on its other side: its row went up, the host's down. Putting each landing right was not enough, as every next hop went the wrong way again, 5 units from where the host's hurt
    // (playthrough-loop 2026-12-30_14-56-02, 1970.6 s, three wizards upon the coffin). So the host tells of each block as it is thrown where it comes down first and which way it hops on.
    [ModFeature]
    internal static class CoffinBlocks
    {
        private sealed class Landing
        {
            public ThrownCoffinBlock It = null!;
            public int Id, Nth;
            public Vector2 Place;
            public bool Waits;
            public float Until;
        }

        private const float ForgetSec = 1f;
        private const int MostWords = 128;

        private static readonly List<Landing> _landings = new List<Landing>(); // guest: those that the host has not told of yet
        private static readonly EarlyNews<Rebound> _words = new EarlyNews<Rebound>(ForgetSec, MostWords); // guest
        private static readonly List<ThrownCoffinBlock> _thrown = new List<ThrownCoffinBlock>(); // guest: those whose way the host has not told of yet
        private static bool _goesOn; // one that has waited comes down now

        private static readonly AccessTools.FieldRef<SuperCoffin, ThrownCoffinBlock> Newest = AccessTools.FieldRefAccess<SuperCoffin, ThrownCoffinBlock>("currentCB");
        private static readonly AccessTools.FieldRef<ThrownCoffinBlock, int> Hops = AccessTools.FieldRefAccess<ThrownCoffinBlock, int>("jumpCounter");
        private static readonly AccessTools.FieldRef<ThrownCoffinBlock, int> MostHops = AccessTools.FieldRefAccess<ThrownCoffinBlock, int>("jumpCountMax");
        private static readonly AccessTools.FieldRef<ThrownItem, Rigidbody2D> Body = AccessTools.FieldRefAccess<ThrownItem, Rigidbody2D>("rigidbody2D");
        private static readonly AccessTools.FieldRef<ThrownItem, Vector2> Start = AccessTools.FieldRefAccess<ThrownItem, Vector2>("startPosition");
        private static readonly AccessTools.FieldRef<ThrownItem, Vector2> Goal = AccessTools.FieldRefAccess<ThrownItem, Vector2>("targetPosition");
        private static readonly AccessTools.FieldRef<ThrownItem, Fall> FallOf = AccessTools.FieldRefAccess<ThrownItem, Fall>("fall");
        private static readonly AccessTools.FieldRef<ThrownItem, BoolVarStatMod> Hovers = AccessTools.FieldRefAccess<ThrownItem, BoolVarStatMod>("ignoreFallMod");

#if DEBUG
        // For coffin-blocks: the host's words arrive so many seconds late, and how often a guest's block went on, ended or turned by them.
        internal static float HoldSec;
        internal static int StatWentOn, StatEnded, StatTurned, StatOtherWay; // the last: its own way was more than a right angle off
        private static readonly List<KeyValuePair<float, Rebound>> _held = new List<KeyValuePair<float, Rebound>>();
#endif

        private static void Init(BepInEx.Configuration.ConfigFile cfg) => Pump.Add(652, "coffin blocks", Tick); // the news is delivered at 650

        private static void Patch(Harmony h)
        {
            h.Patch(AccessTools.DeclaredMethod(typeof(ThrownCoffinBlock), "OnLanding"), prefix: new HarmonyMethod(typeof(CoffinBlocks), nameof(Lands)));
            h.Patch(AccessTools.DeclaredMethod(typeof(SuperCoffin.SuperCoffinBlockBounceState), "CreateBouncingBlock"), postfix: new HarmonyMethod(typeof(CoffinBlocks), nameof(Thrown)));
        }

        private static void OnSceneLoaded(string scene) => Clear();
        private static void OnSessionEnd() => Clear();

        private static void Clear()
        {
            _landings.Clear();
            _thrown.Clear();
            _words.Clear();
#if DEBUG
            _held.Clear();
#endif
        }

        private static bool IsGuest => NetManager.IsConnected && !NetManager.IsHost;

        internal static void Hear(Rebound word)
        {
#if DEBUG
            if (HoldSec > 0f)
            {
                _held.Add(new KeyValuePair<float, Rebound>(Time.time + HoldSec, word));
                return;
            }
#endif
            _words.Add(word, Time.time);
        }

        private static void Thrown(SuperCoffin ___parent)
        {
            if (!NetManager.SessionActive) return;
            var block = Newest(___parent);
            int id = AttackDice.SeedOf(block);
            if (id == 0) return;
            if (NetManager.IsHost)
            {
                Vector2 goal = Goal(block), way = block.jumpVector;
                if (way != Vector2.zero) NetManager.SendMsg(MsgType.Rebound, ReboundWire.Write(Rebound.HopsOn(id, goal.x, goal.y, way.x, way.y)));
            }
            else if (IsGuest && !GoesTheHostsWay(block)) _thrown.Add(block);
        }

        // Guest. False: the host's word is not here yet.
        private static bool GoesTheHostsWay(ThrownCoffinBlock block)
        {
            int id = AttackDice.SeedOf(block);
            if (!(Take(word => word.IsRow && word.Flight == id) is Rebound row)) return false;
            Heading.Read(row.Way, out float x, out float y);
            Vector2 own = block.jumpVector, way = new Vector2(x, y);
            block.jumpVector = way;
#if DEBUG
            if (Vector2.Dot(own, way) < 0f) StatOtherWay++;
#endif
            // Later than its first landing, that landing's own word puts the place right, and this only the way from there.
            if (Hops(block) == 0) TurnBy(block, new Vector2(row.X, row.Y) - Goal(block));
            else if (block.throwInitiated && !block.throwComplete) TurnBy(block, block.jumpRange * (way - own));
            return true;
        }

        private static bool Lands(ThrownCoffinBlock __instance)
        {
            if (_goesOn || !NetManager.SessionActive) return true;
            int id = AttackDice.SeedOf(__instance), nth = Hops(__instance) + 1;
            if (id == 0 || nth > Rebound.MostLandings) return true;
            Vector2 place = __instance.transform.position;
            bool isLast = Hops(__instance) >= MostHops(__instance);
            if (NetManager.IsHost)
            {
                NetManager.SendMsg(MsgType.Rebound, ReboundWire.Write(Rebound.Lands(id, nth, isLast, place.x, place.y)));
                return true;
            }
            if (!IsGuest) return true;
            var landing = new Landing { It = __instance, Id = id, Nth = nth, Place = place, Waits = isLast, Until = Time.time + (isLast ? HostsWord.PatienceSec : ForgetSec) };
            if (WordOn(landing) is Rebound word)
            {
#if DEBUG
                if (isLast && !word.IsLastLanding) StatWentOn++;
#endif
                ComeDownAt(__instance, word);
                return true;
            }
            _landings.Add(landing);
            if (isLast) HoldOverPits(__instance, true); // the game has just let it go
            return !isLast;
        }

        private static Rebound? WordOn(Landing landing) => Take(word => word.IsLanding && word.Flight == landing.Id && word.NthLanding == landing.Nth);

        private static Rebound? Take(System.Predicate<Rebound> which)
        {
            Rebound? found = null;
            _words.Show(Time.time, word =>
            {
                if (found != null || !which(word)) return false;
                found = word;
                return true;
            });
            return found;
        }

        // Before the game's own landing, so that its blow, dust and sound are there too, and the next hop begins there.
        private static void ComeDownAt(ThrownCoffinBlock block, Rebound word)
        {
            PutAt(block, new Vector2(word.X, word.Y));
            MostHops(block) = word.IsLastLanding ? 0 : Mathf.Max(MostHops(block), Hops(block) + 1);
        }

        private static void PutAt(ThrownCoffinBlock block, Vector2 place)
        {
            block.transform.position = new Vector3(place.x, place.y, block.transform.position.z);
            Body(block).MovePosition(place); // the game has just asked for its own goal in this step
        }

        private static void Tick()
        {
            if (!IsGuest) return;
#if DEBUG
            for (int i = 0; i < _held.Count; i++)
                if (Time.time >= _held[i].Key)
                {
                    _words.Add(_held[i].Value, Time.time);
                    _held.RemoveAt(i--);
                }
#endif
            for (int i = _thrown.Count - 1; i >= 0; i--)
                if (_thrown[i] == null || GoesTheHostsWay(_thrown[i])) _thrown.RemoveAt(i);
            for (int i = _landings.Count - 1; i >= 0; i--)
                if (_landings[i].It == null || IsPutRight(_landings[i])) _landings.RemoveAt(i);
            _words.Show(Time.time, _ => false); // forgets those that nobody needed
        }

        // True: nothing more to do for this landing.
        private static bool IsPutRight(Landing landing)
        {
            var word = WordOn(landing);
            if (landing.Waits)
            {
                if (word == null && !HostsWord.IsPast(landing.Until)) return false;
                HoldOverPits(landing.It, false);
                if (word != null) ComeDownAt(landing.It, word.Value);
                _goesOn = true;
                try { landing.It.OnLanding(); } // without the host's word as the game does it
                finally { _goesOn = false; }
#if DEBUG
                if (word != null && !word.Value.IsLastLanding) StatWentOn++;
#endif
                return true;
            }
            if (word == null) return HostsWord.IsPast(landing.Until);
            if (word.Value.IsLastLanding)
            {
                Object.Destroy(landing.It.gameObject); // the host's lies in pieces there
#if DEBUG
                StatEnded++;
#endif
                return true;
            }
            if (Hops(landing.It) == landing.Nth) TurnBy(landing.It, new Vector2(word.Value.X, word.Value.Y) - landing.Place);
            return true;
        }

        // In flight to where it goes from the host's place, arriving at the same time.
        private static void TurnBy(ThrownCoffinBlock block, Vector2 off)
        {
            if (off.magnitude <= LeapTurn.SamePlace) return;
            if (!block.throwInitiated || block.throwComplete) PutAt(block, (Vector2)block.transform.position + off);
            else
            {
                Vector2 from = Start(block), old = Goal(block), goal = old + off;
                LeapTurn.Start(from.x, from.y, old.x, old.y, goal.x, goal.y, AxeLanding.Share(block), out float x, out float y);
                Start(block) = new Vector2(x, y);
                Goal(block) = goal;
                AxeLanding.CountsToTheEnd(block);
            }
#if DEBUG
            StatTurned++;
#endif
        }

        private static void HoldOverPits(ThrownCoffinBlock block, bool holds)
        {
            var fall = FallOf(block);
            if (fall == null) return;
            if (holds) fall.ignoreFall.AddMod(Hovers(block));
            else fall.ignoreFall.RemoveMod(Hovers(block));
        }
    }
}
