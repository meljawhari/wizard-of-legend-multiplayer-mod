using UnityEngine;

namespace WolMultiplayer.Network
{
    /// <summary>
    /// Guest: where the own wizard was when each input was sent (InputState.Seq). The host's
    /// position is about one round trip old and names the last input it includes, so it has to be
    /// compared with this and not with where the wizard is now.
    /// </summary>
    internal sealed class PositionHistory
    {
        // Small differences are walked off, too slowly to notice.
        private const float DriftPerSec = 0.6f;
        // A run hides more. After a stun with the stick held the own wizard starts a round trip after the host's
        // and is behind by that much of a run: 0.7 units at 70 ms, 1.8 at 200 ms (measured).
        private const float ShareOfRun = 0.2f;

        // Just after a blow a difference goes faster, because the next blow may come soon. Slower the smaller it is.
        internal const float AfterBlowSec = 1f;
        private const float GlideSec = 0.2f;
        // An enemy that walks into a standing wizard takes it along, at 5 units a second, and from another side it slips
        // off sooner. Walked off slowly, that grew until the wizard jumped 2.5 to 2.9 units (spells-water 2026-12-27, 149.4 s).
        internal const float Carried = 0.5f;

        // Inputs go out sixty times a second, but only once per picture. Between two that lie further apart than this the picture was slow.
        internal const float SlowSec = 2.2f / 60f;

        // A dash with its slide, a lunge or a leap. The host's wizard is behind in it by what the picture in which it began was late.
        internal const float OneMoveSec = 0.5f;

        // Both only walk or stand: a wizard that is behind after a slow picture of the host's stays behind, for nothing is left that ends sooner here. So the slow picture excuses
        // nothing but the news of itself, whose place is from before it, and the one after it. For half a second the own wizard ran four units beside the host's and the mod found
        // 0.1 (soak-versus-4p 2026-12-29_22-02-09, 1866 s; the same at 1156, 1573 and 1719 s).
        internal const float NewsSec = 0.1f;

        private const int Size = 1024; // more than 5 s even if a button changes on every frame

        private readonly Vector2[] _at = new Vector2[Size]; // without the corrections made up to then
        private readonly ushort[] _seq = new ushort[Size];
        private readonly bool[] _used = new bool[Size];
        private readonly bool[] _runs = new bool[Size], _walks = new bool[Size]; // _walks: runs or stands
        private readonly float[] _sec = new float[Size], _late = new float[Size];
        private readonly float[] _waited = new float[Size]; // how long the host had left inputs lying when it took this one
        private readonly float[] _under = new float[Size];  // how much longer than one of its pictures the host's wizard went on under this one
        private float _heardAt = float.MaxValue;
        private readonly bool[] _alone = new bool[Size];
        private bool _goesAlone;
        private ushort _hostHad;
        private Vector2 _corrected;
        private bool _reacted;
        private ushort _reactedAt;
        private bool _stands;
        private ushort _standsFrom;

        /// <param name="stands">It does nothing by itself: it is moved or not.</param>
        /// <param name="sec">When the picture began, in seconds of any clock: so far the physics had moved the wizard.</param>
        /// <param name="late">How much later the input went out. The same amount too much in all of them does no harm.</param>
        internal void Record(ushort seq, Vector2 position, bool runs = false, bool stands = false, float sec = 0f, float late = 0f)
        {
            _standsFrom = stands && _stands ? Numbers.KeptNear(_standsFrom, seq) : seq;
            _stands = stands;
            int i = seq % Size;
            _seq[i] = seq;
            _used[i] = true;
            _at[i] = position - _corrected;
            _runs[i] = runs;
            _walks[i] = runs || stands;
            _sec[i] = sec;
            _late[i] = late;
            _waited[i] = 0f;
            _under[i] = 0f;
            _alone[i] = _goesAlone;
        }

        /// <summary>
        /// The host refused the cast of that press. Its wizard is not late on this way, it never went it: no slow picture and no input that lay there explains a difference in it
        /// (stun-edge-versus 2026-12-29_16-39-04: the own wizard went home in pieces and stood two units off for 0.8 s).
        /// </summary>
        /// <param name="next">The press of the cast after it, which the host may have made: from there on all is as before. 0 = there is none.</param>
        internal void WentAlone(ushort press, ushort next)
        {
            for (int n = 0; n < Size && press != next && Knows(press); n++, press = Numbers.After(press)) _alone[press % Size] = true;
            _goesAlone = next == 0;
        }

        /// <summary>The refused cast is over, and the slide out of it.</summary>
        internal void AloneNoMore() => _goesAlone = false;

        private bool MayBeLate(ushort seq) => Knows(seq) && !_alone[seq % Size];

        /// <summary>
        /// The host's news names this input as the newest that it had. In a slow picture of the host's the inputs pile up. Its news of that picture names the last of them with
        /// the wizard's place from before the picture, and a dash whose press lay there begins later by as much and stays behind to its end.
        /// Not all of them: a press or release waits for the host's next picture, and what comes after it with it. Then its news names the input before that one while its wizard has
        /// dashed on for all of the slow picture, so the host's is ahead of the own way at that input. That shows in how long no news came: the own wizard was put 2.8 units
        /// forward and back again (own-dash 2026-12-29_16-34-54, 51.9 s: the stick was let go in the slow picture).
        /// </summary>
        /// <param name="news">How many of the host's news it is since the last one heard: more than one if some were lost, or came in one picture here.</param>
        /// <param name="heardAt">When it came, in seconds of any clock.</param>
        internal void HostHas(ushort seq, int news, float heardAt)
        {
            if (Knows(seq)) _under[seq % Size] = System.Math.Max(_under[seq % Size], heardAt - _heardAt - news / 60f);
            _heardAt = heardAt;
            ushort first = Numbers.After(_hostHad);
            if (seq == _hostHad) return;
            if (Knows(_hostHad) && Knows(first) && Knows(seq))
                _waited[seq % Size] = System.Math.Max(0f, SentAt(seq) - SentAt(first) - (news - 1) / 60f);
            _hostHad = seq;
        }

        /// <summary>How long after this press that input went out, in seconds: so old was a cast on the host that ended as its wizard had met that input. False: not known any more.</summary>
        internal bool TryGetAge(ushort press, ushort met, out float sec)
        {
            sec = 0f;
            if (press == 0 || met == 0 || !Knows(press) || !Knows(met)) return false;
            sec = System.Math.Max(0f, SentAt(met) - SentAt(press)); // a blow in the frame of the press can name the input before it
            return true;
        }

        private float SentAt(ushort seq) => _sec[seq % Size] + _late[seq % Size];

        /// <summary>Where the wizard's own steps had led it at that input, without any correction. False if it did not just run.</summary>
        internal bool TryGetRun(ushort seq, out Vector2 way)
        {
            int i = seq % Size;
            way = _at[i];
            return _used[i] && _seq[i] == seq && _runs[i];
        }

        /// <summary>The position at that input, with every correction since then included.</summary>
        internal bool TryGet(ushort seq, out Vector2 position)
        {
            int i = seq % Size;
            position = _at[i] + _corrected;
            return _used[i] && _seq[i] == seq;
        }

        /// <summary>
        /// The same for a comparison with this place of the host's. The host's wizard goes on under this input until the next one goes out, and a slow picture makes that
        /// long: a dash goes 2 units in 50 ms. The slow part of a picture mostly lies before its input goes out (three of four in play). The host then began the dash later
        /// by that much, and stays behind by it to the end. So any place on the own way is right that the host's wizard can have come to by now, and this gives the one
        /// nearest to the host's. Before, the own wizard was put 2 units ahead out of a dash and back in the next picture (moments-versus 2026-12-29_13-06-24, 99.5 s), or
        /// back at its end and forward again (own-dash 2026-12-29_14-33-25, 38.6 s).
        /// A slow picture of the host's leaves its wizard behind in the same way (HostHas), as long as one of the two is in such a move.
        /// </summary>
        /// <param name="hostWalks">The host's only walks or stands by this news.</param>
        internal bool TryGetNear(ushort seq, Vector2 host, bool hostWalks, out Vector2 position)
        {
            if (!TryGet(seq, out position)) return false;
            if (!MayBeLate(seq)) return true;
            int i = seq % Size;
            bool staysBehind = hostWalks && _walks[i];
            float most = _late[i], least = _late[i], waited = _waited[i], under = _under[i];
            for (ushort before = Numbers.Before(seq); MayBeLate(before) && _sec[i] - _sec[before % Size] <= OneMoveSec; before = Numbers.Before(before))
            {
                most = System.Math.Max(most, _late[before % Size]);
                least = System.Math.Min(least, _late[before % Size]);
                if (staysBehind && _sec[i] - _sec[before % Size] > NewsSec) continue;
                waited = System.Math.Max(waited, _waited[before % Size]);
                under = System.Math.Max(under, _under[before % Size]);
            }
            float back = most - _late[i] + System.Math.Max(waited, under); // of the inputs alone it does not show if a release lay among them
            ushort next = Numbers.After(seq);
            float on = Knows(next) ? SentAt(next) - least - _sec[i] : 0f;
            on += under;

            Vector2 here = position;
            float nearest = Square(host - here);
            if (back > SlowSec) Along(seq, false, back, host, ref nearest, ref position);
            if (on > SlowSec) Along(seq, true, on, host, ref nearest, ref position);
            return true;
        }

        private bool Knows(ushort seq) => _used[seq % Size] && _seq[seq % Size] == seq;

        // The nearest place on the own way within so many seconds after (or before) that input.
        private void Along(ushort seq, bool on, float sec, Vector2 host, ref float nearest, ref Vector2 position)
        {
            float from = _sec[seq % Size];
            for (int steps = 0; steps < Size; steps++)
            {
                ushort to = on ? Numbers.After(seq) : Numbers.Before(seq);
                if (!MayBeLate(to)) return;
                float begins = System.Math.Abs(_sec[seq % Size] - from), ends = System.Math.Abs(_sec[to % Size] - from);
                if (begins >= sec) return;
                Vector2 a = _at[seq % Size] + _corrected, way = _at[to % Size] - _at[seq % Size];
                float square = Square(way), goes = ends > sec ? (sec - begins) / (ends - begins) : 1f;
                float share = square < 0.0001f ? 0f : ((host.x - a.x) * way.x + (host.y - a.y) * way.y) / square;
                share = System.Math.Max(0f, System.Math.Min(goes, share));
                var there = new Vector2(a.x + way.x * share, a.y + way.y * share);
                float far = Square(host - there);
                if (far < nearest)
                {
                    nearest = far;
                    position = there;
                }
                seq = to;
            }
        }

        private static float Square(Vector2 v) => v.x * v.x + v.y * v.y;

        /// <summary>
        /// At this input the wizard was still being thrown or held by a hit. The host's copy was hit
        /// about a round trip of inputs earlier, so up to here the two cannot be compared.
        /// </summary>
        internal void Reacted(ushort seq)
        {
            _reacted = true;
            _reactedAt = seq;
        }

        internal bool Comparable(ushort seq)
        {
            if (_reacted && unchecked((short)(seq - _reactedAt)) > 0) _reacted = false;
            return !_reacted;
        }

        /// <summary>It stood at that input and has done so ever since.</summary>
        internal bool StandsSince(ushort seq) => _stands && unchecked((short)(seq - _standsFrom)) >= 0;

        /// <summary>
        /// Closer than this counts as equal. While it walks: one input is up to 1/60 s of running long. One that stands has no such excuse, and at the edge of a
        /// portal's or a shop's zone it matters: the portal did not wake up for a guest who could already use it (playthrough-loop 2026-12-28 on 588, 640.9 s).
        /// </summary>
        internal static float Tolerance(bool stands) => stands ? 0.03f : 0.15f;

        /// <summary>How fast a difference goes while the wizard stands, in units a second.</summary>
        internal static float WalkedOffStanding(float far) => far > Carried ? far / GlideSec : DriftPerSec;

        /// <summary>
        /// How long a physics step lasts for the player. In slow motion the game makes its steps shorter and not fewer, and what is taken back of a
        /// difference in one was next to nothing: after a boss fell, the own wizard stayed up to four units beside the host's for half a second
        /// (playthrough-loop 2026-12-28_07-03-33, 1538.6 s). The news of the host comes by the clock all the while.
        /// </summary>
        internal static float RealSec(float stepSec, float timeScale) => timeScale > 0.001f && timeScale < 1f ? stepSec / timeScale : stepSec;

        /// <summary>How fast a small difference goes, in units a second. runSpeed: 0 if the wizard does not run.</summary>
        internal static float WalkedOffPerSec(float runSpeed) => System.Math.Max(DriftPerSec, runSpeed * ShareOfRun);

        /// <summary>
        /// The same just after a blow. Not for a wizard that runs towards the host's place: it only started a round trip
        /// later (see ShareOfRun), and would be seen to run faster after every blow.
        /// </summary>
        internal static float WalkedOffAfterBlow(Vector2 off, Vector2 run)
        {
            float far = Length(off), speed = Length(run), slow = WalkedOffPerSec(speed);
            bool lagsBehind = speed > 0f && off.x * run.x + off.y * run.y > 0.7f * far * speed;
            return lagsBehind ? slow : System.Math.Max(slow, far / GlideSec);
        }

        private static float Length(Vector2 v) => (float)System.Math.Sqrt(v.x * v.x + v.y * v.y);

        /// <summary>The wizard was moved by this much to agree with the host.</summary>
        internal void Corrected(Vector2 by) => _corrected += by;

        internal void Clear()
        {
            System.Array.Clear(_used, 0, Size); // what the others say counts only with it
            System.Array.Clear(_under, 0, Size);
            System.Array.Clear(_alone, 0, Size);
            _hostHad = 0;
            _corrected = new Vector2(0f, 0f);
            _heardAt = float.MaxValue;
            _goesAlone = false;
            _reacted = false;
            _stands = false;
        }
    }
}
